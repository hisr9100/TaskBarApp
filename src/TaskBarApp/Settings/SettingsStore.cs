using System.Text.Json;
using TaskBarApp.Diagnostics;

namespace TaskBarApp.Settings;

/// <summary>settings.json の読み書き。</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>更新間隔の上限（秒）。1 日。これを超える値は PeriodicTimer が扱えない場合があるため補正する。</summary>
    internal const int MaxRefreshIntervalSeconds = 86400;

    public SettingsStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        FilePath = filePath;
    }

    /// <summary>%AppData%\TaskBarApp\settings.json</summary>
    public static string DefaultFilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TaskBarApp",
        "settings.json");

    public string FilePath { get; }

    /// <summary>
    /// 設定を読み込む。無ければ既定値で作成・保存する。
    /// 壊れていたらログに残して既定値を返す（ファイルは上書きしない）。
    /// </summary>
    public AppSettings LoadOrCreate()
    {
        if (!File.Exists(FilePath))
        {
            var defaults = new AppSettings();
            try
            {
                Save(defaults);
                AppLog.Info($"Settings file created with defaults: {FilePath}");
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Failed to create settings file: {FilePath}", ex);
            }

            return defaults;
        }

        try
        {
            string json = File.ReadAllText(FilePath);
            AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (loaded is null)
            {
                AppLog.Warn($"Settings file is empty or null; using defaults: {FilePath}");
                return new AppSettings();
            }

            return Normalize(loaded);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            AppLog.Error($"Failed to read settings file; using defaults (file left unchanged): {FilePath}", ex);
            return new AppSettings();
        }
    }

    /// <summary>設定を保存する（一時ファイルに書いてから置き換え）。</summary>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string? directory = Path.GetDirectoryName(Path.GetFullPath(FilePath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = JsonSerializer.Serialize(settings, JsonOptions);
        string tempPath = FilePath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, FilePath, overwrite: true);
    }

    /// <summary>
    /// しきい値を 0..100 に、更新間隔を MinRefreshIntervalSeconds..MaxRefreshIntervalSeconds に補正し、
    /// TargetDevices の null/空白要素を除去した新しいインスタンスを返す（ShowNoDevices 等はそのままコピー）。
    /// </summary>
    public static AppSettings Normalize(AppSettings s)
    {
        ArgumentNullException.ThrowIfNull(s);

        List<string> targets = s.TargetDevices is null
            ? new List<string>()
            : s.TargetDevices.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()).ToList();

        return new AppSettings
        {
            TargetDevices = targets,
            ShowNoDevices = s.ShowNoDevices,
            LowBatteryThreshold = Math.Clamp(s.LowBatteryThreshold, 0, 100),
            RefreshIntervalSeconds = Math.Clamp(s.RefreshIntervalSeconds, AppSettings.MinRefreshIntervalSeconds, MaxRefreshIntervalSeconds),
            EnableGattFallback = s.EnableGattFallback,
            StartWithWindows = s.StartWithWindows,
            NotifyLowBattery = s.NotifyLowBattery,
        };
    }
}
