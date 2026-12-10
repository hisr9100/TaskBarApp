using System.Drawing;
using TaskBarApp.UI;

namespace TaskBarApp.Tests;

public class IconRendererTests
{
    [Theory]
    [InlineData(16, "5", IconColorKind.Low)]
    [InlineData(20, "5", IconColorKind.Low)]
    [InlineData(24, "50", IconColorKind.Normal)]
    [InlineData(32, "100", IconColorKind.Normal)]
    [InlineData(16, "100", IconColorKind.Normal)]
    [InlineData(32, "5", IconColorKind.Low)]
    public void Create_ProducesIcon(int size, string text, IconColorKind kind)
    {
        var icon = IconRenderer.Create(new IconAppearance(text, kind), size, out IntPtr h);
        Assert.NotEqual(IntPtr.Zero, h);
        Assert.Equal(size, icon.Width);
        icon.Dispose();
        Assert.True(IconRenderer.DestroyIcon(h));
    }

    [Fact]
    public void Create_InvalidSize_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => IconRenderer.Create(new IconAppearance("1", IconColorKind.Normal), 0, out _));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void RenderBitmap_InvalidSize_Throws(int size)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => IconRenderer.RenderBitmap(new IconAppearance("1", IconColorKind.Normal), size));
    }

    public static IEnumerable<object[]> Cases()
    {
        foreach (int size in new[] { 16, 20, 24, 32 })
        {
            foreach (int pct in new[] { 5, 42, 85, 100 })
            {
                yield return new object[] { size, pct };
            }
        }
    }

    private static bool IsForeground(Color c) => c.A > 128 && c.R > 200 && c.G > 200 && c.B > 200;

    [Theory]
    [MemberData(nameof(Cases))]
    public void RenderBitmap_Layout(int size, int pct)
    {
        var a = IconStyle.Get(pct, 20);
        using Bitmap bmp = IconRenderer.RenderBitmap(a, size);
        Assert.Equal(size, bmp.Width);
        Assert.Equal(size, bmp.Height);

        // 外周 1px に前景がない
        for (int i = 0; i < size; i++)
        {
            Assert.False(IsForeground(bmp.GetPixel(i, 0)), $"top ({i},0)");
            Assert.False(IsForeground(bmp.GetPixel(i, size - 1)), $"bottom ({i},{size - 1})");
            Assert.False(IsForeground(bmp.GetPixel(0, i)), $"left (0,{i})");
            Assert.False(IsForeground(bmp.GetPixel(size - 1, i)), $"right ({size - 1},{i})");
        }

        // 左上・右下の両象限に前景がある
        int half = size / 2;
        bool tl = false, br = false;
        var counts = new Dictionary<int, int>();
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Color c = bmp.GetPixel(x, y);
                if (IsForeground(c))
                {
                    if (x < half && y < half) tl = true;
                    if (x >= half && y >= half) br = true;
                }
                else if (c.A == 255)
                {
                    counts[c.ToArgb()] = counts.GetValueOrDefault(c.ToArgb()) + 1;
                }
            }
        }

        Assert.True(tl, "左上象限に前景なし");
        Assert.True(br, "右下象限に前景なし");

        // 不透明な非前景画素の最頻色が背景色に近い
        Assert.NotEmpty(counts);
        Color mode = Color.FromArgb(counts.OrderByDescending(kv => kv.Value).First().Key);
        Color expected = IconStyle.GetBackground(a.Kind);
        Assert.InRange(mode.R, expected.R - 8, expected.R + 8);
        Assert.InRange(mode.G, expected.G - 8, expected.G + 8);
        Assert.InRange(mode.B, expected.B - 8, expected.B + 8);
    }
}
