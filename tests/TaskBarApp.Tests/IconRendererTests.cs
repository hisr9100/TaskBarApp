using TaskBarApp.UI;

namespace TaskBarApp.Tests;

public class IconRendererTests
{
    [Theory]
    [InlineData(16, "--", IconColorKind.Unavailable)]
    [InlineData(20, "5", IconColorKind.Low)]
    [InlineData(24, "50", IconColorKind.Normal)]
    [InlineData(32, "100", IconColorKind.Normal)]
    [InlineData(16, "100", IconColorKind.Normal)]
    [InlineData(32, "--", IconColorKind.Unavailable)]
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
}
