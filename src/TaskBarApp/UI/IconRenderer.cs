using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TaskBarApp.UI;

/// <summary>
/// 残量アイコンを描画する。角丸四角の背景に、大きい数字を左上、小さい「%」を右下に描く。
/// </summary>
internal static class IconRenderer
{
    private const string FontFamilyName = "Segoe UI";
    private const string PercentText = "%";

    /// <summary>「%」のインク高さのアイコンサイズに対する比率。</summary>
    private const float PercentHeightRatio = 0.34f;

    /// <summary>「%」のインク高さの下限（px）。</summary>
    private const int MinPercentHeightPx = 5;

    /// <summary>列分離（数字の右に %）のときの数字のインク高さ上限（inner に対する比率）。</summary>
    private const float ColumnDigitHeightRatio = 0.80f;

    /// <summary>数字の emSize 探索の刻み（px）。</summary>
    private const float EmStep = 0.25f;

    /// <summary>数字の emSize の下限（px）。</summary>
    private const float MinEmSize = 1f;

    /// <summary>
    /// アイコンを作成する。返る Icon はハンドルを所有しないため、
    /// 使い終わったら Icon.Dispose() の後に <see cref="Destroy"/>(hIcon) を呼ぶこと。
    /// </summary>
    public static Icon Create(IconAppearance a, int sizePx, out IntPtr hIcon)
    {
        using (Bitmap bmp = RenderBitmap(a, sizePx))
        {
            hIcon = bmp.GetHicon();
        }

        return Icon.FromHandle(hIcon);
    }

    /// <summary>GetHicon で作ったハンドルを解放する。ゼロなら何もしない。</summary>
    public static void Destroy(IntPtr hIcon)
    {
        if (hIcon != IntPtr.Zero)
        {
            DestroyIcon(hIcon);
        }
    }

    /// <summary>アイコンの画像を描く。返る Bitmap は呼び出し側が Dispose すること。</summary>
    internal static Bitmap RenderBitmap(IconAppearance a, int sizePx)
    {
        if (sizePx <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sizePx));
        }

        var bmp = new Bitmap(sizePx, sizePx, PixelFormat.Format32bppArgb);
        try
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                float radius = Math.Max(2f, sizePx / 5f);
                using (GraphicsPath path = CreateRoundedRect(new RectangleF(0, 0, sizePx - 1, sizePx - 1), radius))
                using (var bg = new SolidBrush(IconStyle.GetBackground(a.Kind)))
                {
                    g.FillPath(bg, path);
                }

                string digits = a.Text ?? string.Empty;
                if (digits.Length > 0)
                {
                    using (FontFamily family = CreateFontFamily())
                    using (var fg = new SolidBrush(IconStyle.GetForeground(a.Kind)))
                    {
                        DrawText(g, fg, family, digits, sizePx);
                    }
                }
            }

            return bmp;
        }
        catch
        {
            bmp.Dispose();
            throw;
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool DestroyIcon(IntPtr h);

    private static void DrawText(Graphics g, Brush fg, FontFamily family, string digits, int size)
    {
        int pad = Math.Max(1, (int)Math.Round(size / 16.0, MidpointRounding.AwayFromZero));
        int gap = pad;
        int inner = size - (2 * pad);
        float targetPctH = Math.Max(MinPercentHeightPx, (float)Math.Round(size * PercentHeightRatio, MidpointRounding.AwayFromZero));

        // 「%」: インク高さが targetPctH になる emSize を求め、インク右下を (size-pad, size-pad) に揃える。
        float pctEm = EmForInkHeight(family, PercentText, targetPctH);
        using (GraphicsPath pctPath = CreateTextPath(family, PercentText, pctEm))
        {
            RectangleF pb = pctPath.GetBounds();
            float pctW = pb.Width;
            float pctH = pb.Height;

            // 数字: 列分離と行分離のそれぞれで収まる最大の emSize を探し、大きい方を採用する。
            float colEm = FindMaxEm(family, digits, inner - pctW - gap, inner * ColumnDigitHeightRatio);
            float rowEm = FindMaxEm(family, digits, inner, inner - pctH - gap);
            float digitEm = Math.Max(colEm, rowEm);

            using (GraphicsPath digitPath = CreateTextPath(family, digits, digitEm))
            {
                RectangleF db = digitPath.GetBounds();
                using (var m = new Matrix())
                {
                    m.Translate(pad - db.Left, pad - db.Top);
                    digitPath.Transform(m);
                }

                g.FillPath(fg, digitPath);
            }

            using (var m = new Matrix())
            {
                m.Translate(size - pad - pb.Right, size - pad - pb.Bottom);
                pctPath.Transform(m);
            }

            g.FillPath(fg, pctPath);
        }
    }

    /// <summary>インク幅 ≤ maxW かつ インク高さ ≤ maxH となる最大の emSize（EmStep 刻み）。収まらなければ下限。</summary>
    private static float FindMaxEm(FontFamily family, string text, float maxW, float maxH)
    {
        if (maxW <= 0 || maxH <= 0)
        {
            return MinEmSize;
        }

        // 基準サイズの比率から上限を見積もり、そこから刻みで下げる。
        SizeF unit = MeasureInk(family, text, 100f);
        float estimate = Math.Min(
            unit.Width > 0 ? maxW / unit.Width * 100f : maxH,
            unit.Height > 0 ? maxH / unit.Height * 100f : maxW);
        float em = (MathF.Ceiling(estimate / EmStep) + 4) * EmStep;

        while (em > MinEmSize)
        {
            SizeF ink = MeasureInk(family, text, em);
            if (ink.Width <= maxW && ink.Height <= maxH)
            {
                return em;
            }

            em -= EmStep;
        }

        return MinEmSize;
    }

    /// <summary>インク高さがおおよそ targetH になる emSize。</summary>
    private static float EmForInkHeight(FontFamily family, string text, float targetH)
    {
        SizeF unit = MeasureInk(family, text, 100f);
        return unit.Height > 0 ? Math.Max(MinEmSize, targetH / unit.Height * 100f) : targetH;
    }

    private static SizeF MeasureInk(FontFamily family, string text, float emSize)
    {
        using (GraphicsPath path = CreateTextPath(family, text, emSize))
        {
            RectangleF b = path.GetBounds();
            return b.Size;
        }
    }

    private static GraphicsPath CreateTextPath(FontFamily family, string text, float emSize)
    {
        var path = new GraphicsPath();
        path.AddString(text, family, (int)FontStyle.Bold, emSize, PointF.Empty, StringFormat.GenericTypographic);
        return path;
    }

    private static FontFamily CreateFontFamily()
    {
        try
        {
            return new FontFamily(FontFamilyName);
        }
        catch (ArgumentException)
        {
            // フォントが無い環境では既定のサンセリフにする。
            return new FontFamily(System.Drawing.Text.GenericFontFamilies.SansSerif);
        }
    }

    private static GraphicsPath CreateRoundedRect(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
