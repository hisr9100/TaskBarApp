using System.Diagnostics;
using System.Globalization;

namespace TaskBarApp.Diagnostics;

/// <summary>
/// %AppData%\TaskBarApp\app.log への簡易ログ。書き込み失敗は握りつぶす。
/// </summary>
public static class AppLog
{
    private const long MaxLogBytes = 1024 * 1024;
    private const string LogFileName = "app.log";
    private const string OldLogFileName = "app.log.old";

    private static readonly object SyncRoot = new();

    static AppLog()
    {
        string baseDir;
        try
        {
            baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        }
        catch
        {
            baseDir = string.Empty;
        }

        if (string.IsNullOrEmpty(baseDir))
        {
            baseDir = AppContext.BaseDirectory;
        }

        LogDirectory = Path.Combine(baseDir, "TaskBarApp");
    }

    /// <summary>ログ出力先ディレクトリ（%AppData%\TaskBarApp）。</summary>
    public static string LogDirectory { get; }

    public static void Info(string message) => Write("INFO", message, null);

    public static void Warn(string message, Exception? ex = null) => Write("WARN", message, ex);

    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        try
        {
            string timestamp = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture);
            string line = ex is null
                ? $"{timestamp} {level} {message}"
                : $"{timestamp} {level} {message} ({ex})";

            Debug.WriteLine(line);

            lock (SyncRoot)
            {
                Directory.CreateDirectory(LogDirectory);
                string path = Path.Combine(LogDirectory, LogFileName);
                RotateIfNeeded(path);
                File.AppendAllText(path, line + Environment.NewLine);
            }
        }
        catch
        {
            // ログ書き込みの失敗でアプリを止めない。
        }
    }

    private static void RotateIfNeeded(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Exists && info.Length > MaxLogBytes)
            {
                string oldPath = Path.Combine(LogDirectory, OldLogFileName);
                File.Move(path, oldPath, overwrite: true);
            }
        }
        catch
        {
            // ローテーション失敗時はそのまま追記を続ける。
        }
    }
}
