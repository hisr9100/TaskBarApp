using System.Reflection;

namespace TaskBarApp;

/// <summary>アプリのバージョン。値はリポジトリ直下の Directory.Build.props の &lt;Version&gt; から来る。</summary>
public static class AppVersion
{
    /// <summary>表示用のバージョン（例 "0.1.0"）。ビルドメタデータ（+以降）は除く。</summary>
    public static string Display { get; } = Normalize(
        typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(AppVersion).Assembly.GetName().Version?.ToString(3)
        ?? "0.0.0");

    internal static string Normalize(string version)
    {
        int plus = version.IndexOf('+');
        return plus >= 0 ? version[..plus] : version;
    }
}
