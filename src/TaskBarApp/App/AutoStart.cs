using Microsoft.Win32;
using TaskBarApp.Diagnostics;

namespace TaskBarApp.App;

/// <summary>
/// Windows 起動時の自動起動（HKCU\Software\Microsoft\Windows\CurrentVersion\Run への登録/解除）。
/// 管理者権限は不要。登録するのは今動いている exe のパスなので、exe を置き換えた・移動した場合も次の起動で追従する。
/// </summary>
internal static class AutoStart
{
    internal const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string ValueName = "TaskBarApp";

    /// <summary>Run に書くコマンド（空白を含むパスでも動くよう引用符で囲む）。</summary>
    internal static string BuildCommand(string exePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);
        return "\"" + exePath.Trim().Trim('"') + "\"";
    }

    /// <summary>
    /// 設定に合わせて登録状態をそろえる。enabled なら exePath を登録（既に同じ値なら何もしない）、そうでなければ削除する。
    /// 書き換えたら true。
    /// </summary>
    internal static bool Sync(bool enabled, string? exePath, IRunKeyStore store)
    {
        ArgumentNullException.ThrowIfNull(store);

        string? current = store.Get(ValueName);
        if (!enabled)
        {
            if (current is null)
            {
                return false;
            }

            store.Delete(ValueName);
            return true;
        }

        if (string.IsNullOrWhiteSpace(exePath))
        {
            throw new InvalidOperationException("実行ファイルのパスが取得できないため、自動起動を登録できません。");
        }

        string command = BuildCommand(exePath);
        if (string.Equals(current, command, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        store.Set(ValueName, command);
        return true;
    }

    /// <summary>自動起動に登録してよい実行ファイルか（ファイル名が TaskBarApp.exe）。</summary>
    internal static bool IsAppExecutable(string? path) =>
        !string.IsNullOrWhiteSpace(path)
        && string.Equals(Path.GetFileName(path.Trim().Trim('"')), "TaskBarApp.exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>現在のユーザーのレジストリに対して Sync する。失敗はログに残して false を返す。</summary>
    internal static bool TrySyncCurrentUser(bool enabled, out Exception? error)
    {
        error = null;
        try
        {
            // 念のため、TaskBarApp.exe 以外（テストホストや dotnet.exe など）からは登録しない。解除は行ってよい。
            if (enabled && !IsAppExecutable(Environment.ProcessPath))
            {
                AppLog.Warn($"TaskBarApp.exe 以外から起動されているため、自動起動の登録をスキップしました: {Environment.ProcessPath}");
                return true;
            }

            bool changed = Sync(enabled, Environment.ProcessPath, new RegistryRunKeyStore());
            if (changed)
            {
                AppLog.Info(enabled
                    ? $"自動起動を登録しました: {Environment.ProcessPath}"
                    : "自動起動の登録を解除しました。");
            }

            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error(enabled ? "自動起動の登録に失敗しました。" : "自動起動の解除に失敗しました。", ex);
            error = ex;
            return false;
        }
    }
}

/// <summary>Run キーの読み書き（テストで差し替えるための口）。</summary>
internal interface IRunKeyStore
{
    string? Get(string name);

    void Set(string name, string value);

    void Delete(string name);
}

/// <summary>HKCU の Run キー。</summary>
internal sealed class RegistryRunKeyStore : IRunKeyStore
{
    public string? Get(string name)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(AutoStart.RunKeyPath, writable: false);
        return key?.GetValue(name) as string;
    }

    public void Set(string name, string value)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(AutoStart.RunKeyPath, writable: true);
        key.SetValue(name, value, RegistryValueKind.String);
    }

    public void Delete(string name)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(AutoStart.RunKeyPath, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }
}
