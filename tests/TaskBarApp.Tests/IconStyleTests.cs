using TaskBarApp.UI;

namespace TaskBarApp.Tests;

public class IconStyleTests
{
    [Theory]
    [InlineData(20, "20", IconColorKind.Low)]
    [InlineData(21, "21", IconColorKind.Normal)]
    [InlineData(0, "0", IconColorKind.Low)]
    [InlineData(100, "100", IconColorKind.Normal)]
    [InlineData(-5, "0", IconColorKind.Low)]
    [InlineData(150, "100", IconColorKind.Normal)]
    public void Get_Boundaries(int pct, string text, IconColorKind kind)
    {
        var a = IconStyle.Get(pct, 20);
        Assert.Equal(text, a.Text);
        Assert.Equal(kind, a.Kind);
    }

    [Fact]
    public void Get_Middle_IsNormal()
    {
        var a = IconStyle.Get(50, 20);
        Assert.Equal("50", a.Text);
        Assert.Equal(IconColorKind.Normal, a.Kind);
    }

    [Fact]
    public void Get_TextHasNoPercentSign()
    {
        Assert.DoesNotContain("%", IconStyle.Get(77, 20).Text);
    }

    [Theory]
    [InlineData(IconColorKind.Normal, 0x2E, 0x7D, 0x32)]
    [InlineData(IconColorKind.Low, 0xD1, 0x34, 0x38)]
    public void Colors(IconColorKind kind, int r, int g, int b)
    {
        var bg = IconStyle.GetBackground(kind);
        Assert.Equal((255, r, g, b), (bg.A, bg.R, bg.G, bg.B));
        var fg = IconStyle.GetForeground(kind);
        Assert.Equal((255, 255, 255, 255), (fg.A, fg.R, fg.G, fg.B));
    }
}
