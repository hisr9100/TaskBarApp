using TaskBarApp.Providers.Logitech;

namespace TaskBarApp.Tests;

public class HidPlusPlusTests
{
    private const byte Sw = 0x0B;

    [Fact]
    public void BuildRequest_Short_LaysOutHeaderAndParams()
    {
        byte[] r = HidPlusPlus.BuildRequest(7, 0x01, 0x00, 0, Sw, new byte[] { 0x10, 0x04 });
        Assert.Equal(new byte[] { 0x10, 0x01, 0x00, 0x0B, 0x10, 0x04, 0x00 }, r);
    }

    [Fact]
    public void BuildRequest_Long_UsesLongReportId()
    {
        byte[] r = HidPlusPlus.BuildRequest(20, 0xFF, 0x06, 1, Sw, ReadOnlySpan<byte>.Empty);
        Assert.Equal(20, r.Length);
        Assert.Equal(0x11, r[0]);
        Assert.Equal(0x1B, r[3]);
    }

    [Fact]
    public void BuildRequest_InvalidLength_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => HidPlusPlus.BuildRequest(8, 1, 0, 0, Sw, ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void ClassifyReply_MatchingResponse()
    {
        byte[] report = { 0x11, 0x01, 0x06, 0x1B, 0x55, 0x08, 0x00, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        Assert.Equal(HidppReplyKind.Match, HidPlusPlus.ClassifyReply(report, 0x01, 0x06, 1, Sw, out _));
        Assert.Equal(new byte[] { 0x55, 0x08, 0x00, 0x00 }, HidPlusPlus.GetParameters(report)[..4]);
    }

    [Fact]
    public void ClassifyReply_OtherSoftwareId_IsIgnored()
    {
        // 他アプリ（別のソフトウェア ID）宛ての応答は拾わない。
        byte[] report = { 0x11, 0x01, 0x06, 0x1A, 0x55, 0x08, 0x00, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        Assert.Equal(HidppReplyKind.None, HidPlusPlus.ClassifyReply(report, 0x01, 0x06, 1, Sw, out _));
    }

    [Fact]
    public void ClassifyReply_OtherDevice_IsIgnored()
    {
        byte[] report = { 0x11, 0x02, 0x06, 0x1B, 0x55, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        Assert.Equal(HidppReplyKind.None, HidPlusPlus.ClassifyReply(report, 0x01, 0x06, 1, Sw, out _));
    }

    [Fact]
    public void ClassifyReply_Hidpp10Error()
    {
        // レシーバーが「そのインデックスのデバイスは無い」と返すエラー。
        byte[] report = { 0x10, 0x02, 0x8F, 0x00, 0x1B, 0x08, 0x00 };
        Assert.Equal(HidppReplyKind.Error, HidPlusPlus.ClassifyReply(report, 0x02, 0x00, 1, Sw, out byte err));
        Assert.Equal(0x08, err);
    }

    [Fact]
    public void ClassifyReply_Hidpp20Error()
    {
        byte[] report = { 0x11, 0x01, 0xFF, 0x06, 0x1B, 0x05, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        Assert.Equal(HidppReplyKind.Error, HidPlusPlus.ClassifyReply(report, 0x01, 0x06, 1, Sw, out byte err));
        Assert.Equal(0x05, err);
    }

    [Theory]
    [InlineData(new byte[] { 0x12, 0x34 })]
    [InlineData(new byte[] { 0x10, 0x01, 0x00 })]
    public void ClassifyReply_GarbageOrShort_IsNone(byte[] report)
    {
        Assert.Equal(HidppReplyKind.None, HidPlusPlus.ClassifyReply(report, 0x01, 0x00, 0, Sw, out _));
    }

    [Theory]
    [InlineData(new byte[] { 85, 0x08, 0, 0 }, new byte[] { 0x0F, 0x07 }, 85)]
    [InlineData(new byte[] { 100, 0x08, 2, 1 }, new byte[] { 0x0F, 0x07 }, 100)]
    [InlineData(new byte[] { 0, 0x01, 0, 0 }, new byte[] { 0x0F, 0x07 }, 0)]
    [InlineData(new byte[] { 0, 0x04, 0, 0 }, new byte[] { 0x0F, 0x01 }, 50)]   // % 非対応 → レベルから概算
    [InlineData(new byte[] { 0, 0x02, 0, 0 }, new byte[0], 0)]                  // caps 不明 → % 対応とみなす
    [InlineData(new byte[] { 0, 0x00, 0, 0 }, new byte[] { 0x0F, 0x01 }, null)]
    [InlineData(new byte[] { 0xC8, 0x08, 0, 0 }, new byte[] { 0x0F, 0x07 }, 100)] // 範囲外 → レベルから
    [InlineData(new byte[] { 50 }, new byte[] { 0x0F, 0x07 }, null)]             // 短すぎ
    public void ParseUnifiedBatteryPercent(byte[] status, byte[] caps, int? expected)
    {
        Assert.Equal(expected, HidPlusPlus.ParseUnifiedBatteryPercent(status, caps));
    }

    [Theory]
    [InlineData(new byte[] { 60, 50, 0 }, 60)]
    [InlineData(new byte[] { 0, 0, 0 }, null)]
    [InlineData(new byte[] { 101, 0, 0 }, null)]
    [InlineData(new byte[0], null)]
    public void ParseBatteryLevelStatusPercent(byte[] status, int? expected)
    {
        Assert.Equal(expected, HidPlusPlus.ParseBatteryLevelStatusPercent(status));
    }

    [Fact]
    public void TryParseInterfacePath_ShortAndLongCollectionsShareGroupKey()
    {
        const string shortPath = @"\\?\HID#VID_046D&PID_C547&MI_02&Col01#7&1111aaaa&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";
        const string longPath = @"\\?\hid#vid_046d&pid_c547&mi_02&col02#7&1111aaaa&0&0001#{4d1e55b2-f16f-11cf-88cb-001111000030}";

        Assert.True(HidPlusPlus.TryParseInterfacePath(shortPath, out ushort pid1, out string key1));
        Assert.True(HidPlusPlus.TryParseInterfacePath(longPath, out ushort pid2, out string key2));
        Assert.Equal(0xC547, pid1);
        Assert.Equal(0xC547, pid2);
        Assert.Equal(key1, key2);
    }

    [Fact]
    public void TryParseInterfacePath_DifferentReceivers_HaveDifferentKeys()
    {
        const string a = @"\\?\HID#VID_046D&PID_C547&MI_02&Col01#7&1111aaaa&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";
        const string b = @"\\?\HID#VID_046D&PID_C547&MI_02&Col01#7&2222bbbb&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";

        Assert.True(HidPlusPlus.TryParseInterfacePath(a, out _, out string ka));
        Assert.True(HidPlusPlus.TryParseInterfacePath(b, out _, out string kb));
        Assert.NotEqual(ka, kb);
    }

    [Theory]
    [InlineData(@"\\?\HID#VID_046D&PID_C232#2&3333cccc&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}\KBD", true)]
    [InlineData(@"\\?\HID#VID_045E&PID_0001&MI_02&Col01#7&1111aaaa&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TryParseInterfacePath_OnlyLogitechUsbHid(string? path, bool expected)
    {
        Assert.Equal(expected, HidPlusPlus.TryParseInterfacePath(path, out _, out _));
    }

    [Fact]
    public void MakeDeviceId_IsNotMistakenForBluetoothAddress()
    {
        string id = HidPlusPlus.MakeDeviceId(0xC547, 1);
        Assert.Equal("LOGI-C547-01", id);
        Assert.Null(TaskBarApp.Core.DeviceFilter.TryNormalizeAddress(id));
    }
}
