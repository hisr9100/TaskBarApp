using TaskBarApp.Providers;

namespace TaskBarApp.Tests;

public class BluetoothAddressTests
{
    [Theory]
    [InlineData(@"BTHENUM\{0000111E-0000-1000-8000-00805F9B34FB}_VID&000102B0_PID&0000\7&1234567&0&001122AABBCC_C00000000")]
    [InlineData(@"BTHENUM\{0000111e-0000-1000-8000-00805f9b34fb}_vid&000102b0_pid&0000\7&1234567&0&001122aabbcc_c00000000")]
    [InlineData(@"BTHENUM\DEV_001122AABBCC\7&1234ABC&0&BLUETOOTHDEVICE_001122AABBCC")]
    [InlineData(@"BTHENUM\Dev_001122aabbcc\7&1234abc&0&bluetoothdevice_001122aabbcc")]
    public void ExtractFromInstanceId_ReturnsSingleAddress(string id)
    {
        var result = BluetoothAddress.ExtractFromInstanceId(id);
        Assert.Equal(new[] { "001122AABBCC" }, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ExtractFromInstanceId_NullOrEmpty_ReturnsEmpty(string? id)
    {
        Assert.Empty(BluetoothAddress.ExtractFromInstanceId(id!));
    }

    [Theory]
    [InlineData("00:11:22:aa:bb:cc")]
    [InlineData("00:11:22:AA:BB:CC")]
    [InlineData("00-11-22-aa-bb-cc")]
    [InlineData("001122AABBCC")]
    [InlineData("001122aabbcc")]
    public void TryNormalize_Valid(string text)
    {
        Assert.True(BluetoothAddress.TryNormalize(text, out var address));
        Assert.Equal("001122AABBCC", address);
    }

    [Theory]
    [InlineData("A00CE23491C")]
    [InlineData("001122AABBCCD")]
    [InlineData("A00CE23491CG")]
    [InlineData("hello world!")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void TryNormalize_Invalid(string? text)
    {
        Assert.False(BluetoothAddress.TryNormalize(text, out var address));
        Assert.Equal(string.Empty, address);
    }

    [Fact]
    public void FromUInt64_FormatsAndZeroPads()
    {
        Assert.Equal("001122AABBCC", BluetoothAddress.FromUInt64(0x001122AABBCC));
        Assert.Equal("000000000001", BluetoothAddress.FromUInt64(1));
        Assert.Equal("000000000000", BluetoothAddress.FromUInt64(0));
    }

    [Fact]
    public void InstanceIdContains_Behaves()
    {
        const string id = @"BTHENUM\{0000111E-0000-1000-8000-00805F9B34FB}_VID&000102B0_PID&0000\7&1234567&0&001122AABBCC_C00000000";
        Assert.True(BluetoothAddress.InstanceIdContains(id, "001122AABBCC"));
        Assert.True(BluetoothAddress.InstanceIdContains(id, "00:11:22:aa:bb:cc"));
        Assert.True(BluetoothAddress.InstanceIdContains(id, "00-11-22-aa-bb-cc"));
        Assert.False(BluetoothAddress.InstanceIdContains(id, "001122DDEEFF"));
        Assert.False(BluetoothAddress.InstanceIdContains(id, "00805F9B34FB"));
        Assert.False(BluetoothAddress.InstanceIdContains(id, "invalid"));
    }
}
