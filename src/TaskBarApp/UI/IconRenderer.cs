using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace TaskBarApp.UI;

/// <summary>残量アイコンを描画する。</summary>
internal static class IconRenderer
{
    private const string FontFamilyName = "Segoe UI";

    /// <summary>
    /// アイコンを作成する。返る Icon はハンドルを所有しないため、
    /// 使い終わったら Icon.Dispose() の後に <see cref="Destroy"/>(hIcon) を呼ぶこと。
    /// </summary>
    public static Icon Create(IconAppearance a, int sizePx, out IntPtr hIcon)
    {
        if (sizePx <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sizePx));
        }

        using (var bmp = new Bitmap(sizePx, sizePx, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                float radius = Math.Max(2f, sizePx / 5f);
                using (GraphicsPath path = CreateRoundedRect(new RectangleF(0, 0, sizePx - 1, sizePx - 1), radius))
                using (var bg = new SolidBrush(IconStyle.GetBackground(a.Kind)))
                {
                    g.FillPath(bg, path);
                }

                string text = a.Text ?? string.Empty;
                if (text.Length > 0)
                {
                    float maxWidth = sizePx - 1f;
                    float fontPx = text.Length >= 3 ? sizePx * 0.5f : sizePx * 0.72f;
                    const float MinFontPx = 4f;

                    using (var format = new StringFormat(StringFormat.GenericTypographic))
                    {
                        format.Alignment = StringAlignment.Center;
                        format.LineAlignment = StringAlignment.Center;
                        format.FormatFlags |= StringFormatFlags.NoWrap;

                        Font font = new Font(FontFamilyName, fontPx, FontStyle.Bold, GraphicsUnit.Pixel);
                        try
                        {
                            while (fontPx > MinFontPx && g.MeasureString(text, font, PointF.Empty, format).Width > maxWidth)
                            {
                                fontPx -= 0.5f;
                                font.Dispose();
                                font = new Font(FontFamilyName, fontPx, FontStyle.Bold, GraphicsUnit.Pixel);
                            }

                            using (var fg = new SolidBrush(IconStyle.GetForeground(a.Kind)))
                            {
                                var rect = new RectangleF(0, 0, sizePx, sizePx);
                                g.DrawString(text, font, fg, rect, format);
                            }
                        }
                        finally
                        {
                            font.Dispose();
                        }
                    }
                }
            }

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

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool DestroyIcon(IntPtr h);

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
