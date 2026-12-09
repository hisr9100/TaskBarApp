using System.Drawing;
using System.Globalization;
using TaskBarApp.Models;

namespace TaskBarApp.UI;

/// <summary>アイコンの配色区分。</summary>
public enum IconColorKind
{
    Normal,
    Low,
    Unavailable,
}

/// <summary>アイコンに描く内容（文字列と配色区分）。</summary>
public readonly record struct IconAppearance(string Text, IconColorKind Kind);

/// <summary>デバイス状態からアイコンの見た目を決める。</summary>
public static class IconStyle
{
    private const string UnavailableText = "--";

    private static readonly Color NormalBackground = Color.FromArgb(0x2E, 0x7D, 0x32);
    private static readonly Color LowBackground = Color.FromArgb(0xD1, 0x34, 0x38);
    private static readonly Color UnavailableBackground = Color.FromArgb(0x80, 0x80, 0x80);

    /// <summary>状態としきい値からアイコンの見た目を求める。</summary>
    public static IconAppearance Get(DeviceState? state, int lowThreshold)
    {
        if (state is null
            || state.Connection == ConnectionState.Disconnected
            || state.BatteryPercent is null)
        {
            return new IconAppearance(UnavailableText, IconColorKind.Unavailable);
        }

        int percent = Math.Clamp(state.BatteryPercent.Value, 0, 100);
        IconColorKind kind = percent <= lowThreshold ? IconColorKind.Low : IconColorKind.Normal;
        return new IconAppearance(percent.ToString(CultureInfo.InvariantCulture), kind);
    }

    /// <summary>配色区分に対応する背景色。</summary>
    public static Color GetBackground(IconColorKind kind) => kind switch
    {
        IconColorKind.Normal => NormalBackground,
        IconColorKind.Low => LowBackground,
        _ => UnavailableBackground,
    };

    /// <summary>配色区分に対応する文字色（常に白）。</summary>
    public static Color GetForeground(IconColorKind kind) => Color.White;
}
