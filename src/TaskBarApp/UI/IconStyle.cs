using System.Drawing;
using System.Globalization;

namespace TaskBarApp.UI;

/// <summary>アイコンの配色区分。</summary>
public enum IconColorKind
{
    Normal,
    Low,
}

/// <summary>アイコンに描く内容（残量の数字と配色区分）。Text は "0".."100" の数字のみで % は含めない。</summary>
public readonly record struct IconAppearance(string Text, IconColorKind Kind);

/// <summary>残量からアイコンの見た目を決める。</summary>
public static class IconStyle
{
    private static readonly Color NormalBackground = Color.FromArgb(0x2E, 0x7D, 0x32);
    private static readonly Color LowBackground = Color.FromArgb(0xD1, 0x34, 0x38);

    /// <summary>残量（0..100 に丸める）としきい値からアイコンの見た目を求める。残量がしきい値以下なら Low。</summary>
    public static IconAppearance Get(int batteryPercent, int lowThreshold)
    {
        int percent = Math.Clamp(batteryPercent, 0, 100);
        IconColorKind kind = percent <= lowThreshold ? IconColorKind.Low : IconColorKind.Normal;
        return new IconAppearance(percent.ToString(CultureInfo.InvariantCulture), kind);
    }

    /// <summary>配色区分に対応する背景色。</summary>
    public static Color GetBackground(IconColorKind kind) => kind switch
    {
        IconColorKind.Low => LowBackground,
        _ => NormalBackground,
    };

    /// <summary>配色区分に対応する文字色（常に白）。</summary>
    public static Color GetForeground(IconColorKind kind) => Color.White;
}
