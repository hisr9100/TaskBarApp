using TaskBarApp.UI;

namespace TaskBarApp.Tests;

public class AppIconTests
{
    [Fact]
    public void ResourceName_IsEmbeddedInAssembly()
    {
        string[] names = typeof(AppIcon).Assembly.GetManifestResourceNames();
        Assert.Contains(AppIcon.ResourceName, names);
    }

    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(32)]
    [InlineData(40)]
    public void Create_ReturnsIconOfRequestedSize(int size)
    {
        using var icon = AppIcon.Create(size);
        Assert.Equal(size, icon.Width);
        Assert.Equal(size, icon.Height);
    }

    [Fact]
    public void GetShared_SameSize_ReturnsSameInstance()
    {
        // 共有インスタンスは Dispose しない
        var a = AppIcon.GetShared(16);
        var b = AppIcon.GetShared(16);
        Assert.Same(a, b);
        Assert.Equal(16, a.Width);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_NonPositiveSize_Throws(int size)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AppIcon.Create(size));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void GetShared_NonPositiveSize_Throws(int size)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AppIcon.GetShared(size));
    }
}
