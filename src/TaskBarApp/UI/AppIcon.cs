using System.Drawing;

namespace TaskBarApp.UI;

/// <summary>埋め込みリソースのアプリアイコン（Resources\app.ico）を読み込む。</summary>
internal static class AppIcon
{
    /// <summary>app.ico の埋め込みリソース名（csproj の LogicalName と一致させる）。</summary>
    public const string ResourceName = "TaskBarApp.Resources.app.ico";

    private static readonly object CacheLock = new();
    private static readonly Dictionary<int, Icon> Cache = new();

    /// <summary>指定サイズに最も近い画像で新しい Icon を作る。呼び出し側が Dispose する。</summary>
    /// <exception cref="ArgumentOutOfRangeException">sizePx が 0 以下。</exception>
    /// <exception cref="InvalidOperationException">埋め込みリソースが見つからない。</exception>
    public static Icon Create(int sizePx)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizePx);

        using Stream stream = typeof(AppIcon).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"埋め込みリソース '{ResourceName}' が見つかりません。");
        return new Icon(stream, new Size(sizePx, sizePx));
    }

    /// <summary>サイズ別にキャッシュした共有インスタンス。NotifyIcon.Icon / Form.Icon 用。絶対に Dispose しないこと（プロセス終了まで保持）。</summary>
    /// <exception cref="ArgumentOutOfRangeException">sizePx が 0 以下。</exception>
    /// <exception cref="InvalidOperationException">埋め込みリソースが見つからない。</exception>
    public static Icon GetShared(int sizePx)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizePx);

        lock (CacheLock)
        {
            if (!Cache.TryGetValue(sizePx, out Icon? icon))
            {
                icon = Create(sizePx);
                Cache[sizePx] = icon;
            }

            return icon;
        }
    }
}
