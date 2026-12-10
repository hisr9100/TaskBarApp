using System.Globalization;
using TaskBarApp.Models;

namespace TaskBarApp.UI;

/// <summary>トレイアイコンのツールチップ文字列を作る。</summary>
public static class TooltipFormatter
{
    /// <summary>ツールチップの最大文字数（UTF-16 単位）。</summary>
    public const int MaxLength = 63;

    /// <summary>表示対象の端末がないとき（placeholder アイコン）のツールチップ。</summary>
    public const string NoDevicesText = "TaskBarApp - 接続中の端末なし";

    /// <summary>ShowNoDevices（設定で何も表示しない）のときの placeholder アイコンのツールチップ。</summary>
    public const string HiddenByUserText = "TaskBarApp - 表示する端末なし（設定で非表示）";

    /// <summary>表示対象の端末アイコンが 1 つも作れず、代わりに placeholder アイコンを出しているときのツールチップ。</summary>
    public const string IconErrorText = "TaskBarApp - アイコンの作成に失敗しました";

    private const string Ellipsis = "…";

    /// <summary>状態からツールチップ文字列を作る。timeZone が null ならローカル時刻。</summary>
    public static string Format(DeviceState state, TimeZoneInfo? timeZone = null)
    {
        ArgumentNullException.ThrowIfNull(state);

        string detail;
        if (state.BatteryPercent is null)
        {
            detail = "取得不可";
        }
        else
        {
            int percent = Math.Clamp(state.BatteryPercent.Value, 0, 100);
            string percentText = percent.ToString(CultureInfo.InvariantCulture) + "%";
            if (state.LastUpdated is { } updated)
            {
                DateTimeOffset converted = TimeZoneInfo.ConvertTime(updated, timeZone ?? TimeZoneInfo.Local);
                detail = $"{percentText} ({converted.ToString("HH:mm", CultureInfo.InvariantCulture)} 更新)";
            }
            else
            {
                detail = percentText;
            }
        }

        string suffix = "\n" + detail;
        string name = state.Name ?? string.Empty;
        if (name.Length + suffix.Length <= MaxLength)
        {
            return name + suffix;
        }

        int keep = MaxLength - suffix.Length - Ellipsis.Length;
        if (keep <= 0)
        {
            return (Ellipsis + suffix).Length <= MaxLength ? Ellipsis + suffix : suffix[..Math.Min(suffix.Length, MaxLength)];
        }

        // サロゲートペアを途中で切らない。
        if (char.IsHighSurrogate(name[keep - 1]))
        {
            keep--;
        }

        return name[..keep] + Ellipsis + suffix;
    }
}
