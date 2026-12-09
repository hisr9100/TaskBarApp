using TaskBarApp.Providers;

namespace TaskBarApp.Tests;

public class PureFunctionTests
{
    [Theory]
    [InlineData(0x03u, new byte[] { 50 }, 50)]
    [InlineData(0x03u, new byte[] { 0 }, 0)]
    [InlineData(0x03u, new byte[] { 100 }, 100)]
    [InlineData(0x03u, new byte[] { 101 }, null)]
    [InlineData(0x02u, new byte[] { 0xFF }, null)]
    [InlineData(0x02u, new byte[] { 40 }, 40)]
    [InlineData(0x05u, new byte[] { 100, 0 }, 100)]
    [InlineData(0x05u, new byte[] { 200, 0 }, null)]
    [InlineData(0x07u, new byte[] { 80, 0, 0, 0 }, 80)]
    [InlineData(0x07u, new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }, null)]
    [InlineData(0x03u, new byte[] { }, null)]
    [InlineData(0x05u, new byte[] { 50 }, null)]
    [InlineData(0x07u, new byte[] { 50, 0, 0 }, null)]
    [InlineData(0x11u, new byte[] { 50, 0, 0, 0 }, null)]
    public void DecodeBatteryValue_Cases(uint type, byte[] data, int? expected)
        => Assert.Equal(expected, PnpBatteryProvider.DecodeBatteryValue(type, data));

    [Fact]
    public void SplitMultiSz_Empty_IsEmpty() => Assert.Empty(CfgMgrNative.SplitMultiSz(Array.Empty<char>()));

    [Fact]
    public void SplitMultiSz_TwoStrings() => Assert.Equal(new[] { "a", "b" }, CfgMgrNative.SplitMultiSz("a\0b\0\0".ToCharArray()));

    [Fact]
    public void SplitMultiSz_OnlyNul_IsEmpty() => Assert.Empty(CfgMgrNative.SplitMultiSz("\0".ToCharArray()));

    [Fact]
    public void SplitMultiSz_SingleTerminated() => Assert.Equal(new[] { "a" }, CfgMgrNative.SplitMultiSz("a\0".ToCharArray()));

    [Fact]
    // 既知の制限: NUL 終端のない入力は要素として確定されず空になる。
    // 実際の API は常に NUL 終端を返すため実害はない。
    public void SplitMultiSz_NoTerminator_KnownLimitation_ReturnsEmpty()
        => Assert.Empty(CfgMgrNative.SplitMultiSz("ab".ToCharArray()));
}
