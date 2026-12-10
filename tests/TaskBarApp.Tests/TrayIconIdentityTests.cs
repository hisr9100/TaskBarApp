using TaskBarApp.UI;

namespace TaskBarApp.Tests;

public class TrayIconIdentityTests
{
    private const string Placeholder = "__app__";

    [Fact]
    public void WinFormsInternals_AreAsExpected()
    {
        // .NET の更新で NotifyIcon の内部実装が変わったら、ここで気づけるようにする。
        Assert.True(TrayIconIdentity.IsSupported);
    }

    [Fact]
    public void Placeholder_UsesFixedId()
    {
        Assert.Equal(TrayIconIdentity.PlaceholderId, TrayIconIdentity.GetStableId(Placeholder, Placeholder));
    }

    [Theory]
    [InlineData("001122AABBCC")]
    [InlineData("LOGI-C547-1")]
    public void DeviceId_IsDeterministicAndOutsideAutoRange(string key)
    {
        uint a = TrayIconIdentity.GetStableId(key, Placeholder);
        Assert.Equal(a, TrayIconIdentity.GetStableId(key, Placeholder));
        Assert.Equal(a, TrayIconIdentity.GetStableId(key.ToLowerInvariant(), Placeholder));
        Assert.True(a >= TrayIconIdentity.MinDeviceId);
        Assert.True(a <= int.MaxValue);
    }

    [Fact]
    public void DifferentDevices_GetDifferentIds()
    {
        Assert.NotEqual(
            TrayIconIdentity.GetStableId("001122AABBCC", Placeholder),
            TrayIconIdentity.GetStableId("001122AABBCD", Placeholder));
    }

    [Fact]
    public void PickUnused_SkipsUsedIds()
    {
        Assert.Equal(5000u, TrayIconIdentity.PickUnused(5000, new HashSet<uint>()));
        Assert.Equal(5002u, TrayIconIdentity.PickUnused(5000, new HashSet<uint> { 5000, 5001 }));
    }

    [Fact]
    public void TryAssign_SetsIdBeforeShowing()
    {
        using var icon = new NotifyIcon();
        Assert.True(TrayIconIdentity.TryAssign(icon, 123456));
        Assert.Equal(123456u, TrayIconIdentity.GetId(icon));
    }
}
