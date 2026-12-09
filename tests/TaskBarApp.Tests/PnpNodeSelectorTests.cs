using TaskBarApp.Providers;

namespace TaskBarApp.Tests;

public class PnpNodeSelectorTests
{
    private const string Addr = "001122AABBCC";
    private const string Hfp111E = @"BTHENUM\{0000111E-0000-1000-8000-00805F9B34FB}_VID&000102B0_PID&0000\7&1234567&0&001122AABBCC_C00000000";
    private const string Hfp111F = @"BTHENUM\{0000111F-0000-1000-8000-00805F9B34FB}_VID&000102B0_PID&0000\7&1234567&0&001122AABBCC_C00000000";
    private const string Svc110B = @"BTHENUM\{0000110B-0000-1000-8000-00805F9B34FB}_VID&000102B0_PID&0000\7&1234567&0&001122AABBCC_C00000000";
    private const string Svc110E = @"BTHENUM\{0000110E-0000-1000-8000-00805F9B34FB}_VID&000102B0_PID&0000\7&1234567&0&001122AABBCC_C00000000";
    private const string Dev = @"BTHENUM\DEV_001122AABBCC\7&1234ABC&0&BLUETOOTHDEVICE_001122AABBCC";
    private const string Ble180F = @"BTHLEDEVICE\{0000180F-0000-1000-8000-00805F9B34FB}_DEV_VID&01_001122AABBCC\8&1&0&001122AABBCC";
    private const string BleDev = @"BTHLE\DEV_001122AABBCC\7&2&0&001122AABBCC";
    private const string Other = @"USB\VID_1234&PID_5678\001122AABBCC";
    private const string OtherAddr = @"BTHENUM\DEV_001122DDEEFF\7&1234ABC&0&BLUETOOTHDEVICE_001122DDEEFF";

    [Fact]
    public void Hfp111E_BeforeDev()
    {
        var r = PnpNodeSelector.OrderCandidates(new[] { Dev, Hfp111E }, Addr);
        Assert.Equal(new[] { Hfp111E, Dev }, r);
    }

    [Fact]
    public void OtherAddress_Excluded()
    {
        var r = PnpNodeSelector.OrderCandidates(new[] { OtherAddr, Dev, Hfp111E }, Addr);
        Assert.DoesNotContain(OtherAddr, r);
        Assert.Equal(2, r.Count);
        Assert.Empty(PnpNodeSelector.OrderCandidates(new[] { OtherAddr }, Addr));
    }

    [Fact]
    public void WithoutHfp111E_ServiceNodesBeforeDev_And111FFirst()
    {
        var r = PnpNodeSelector.OrderCandidates(new[] { Dev, Svc110B, Hfp111F, Svc110E }, Addr);
        Assert.Equal(new[] { Hfp111F, Svc110B, Svc110E, Dev }, r);
    }

    [Fact]
    public void FullPriorityOrder_IncludingBle()
    {
        var r = PnpNodeSelector.OrderCandidates(
            new[] { Other, BleDev, Ble180F, Dev, Svc110B, Hfp111F, Hfp111E }, Addr);
        Assert.Equal(new[] { Hfp111E, Hfp111F, Svc110B, Dev, Ble180F, BleDev, Other }, r);
    }

    [Fact]
    public void SamePriority_DeterministicRegardlessOfInputOrder()
    {
        var items = new[] { Hfp111E, Hfp111F, Svc110B, Svc110E, Dev, Ble180F, BleDev, Other };
        var expected = PnpNodeSelector.OrderCandidates(items, Addr);
        var rng = new Random(12345);
        for (int i = 0; i < 50; i++)
        {
            var shuffled = items.OrderBy(_ => rng.Next()).ToArray();
            Assert.Equal(expected, PnpNodeSelector.OrderCandidates(shuffled, Addr));
        }
        // 同順位 (110B < 110E) は昇順
        Assert.True(expected.ToList().IndexOf(Svc110B) < expected.ToList().IndexOf(Svc110E));
    }

    [Fact]
    public void PrefixMatching_IsCaseInsensitive()
    {
        string lower111E = Hfp111E.ToLowerInvariant();
        string lowerDev = @"BTHENUM\Dev_001122aabbcc\7&1234abc&0&bluetoothdevice_001122aabbcc";
        var r = PnpNodeSelector.OrderCandidates(new[] { lowerDev, lower111E }, Addr);
        Assert.Equal(new[] { lower111E, lowerDev }, r);

        var ble = PnpNodeSelector.OrderCandidates(
            new[] { BleDev.ToLowerInvariant(), Ble180F.ToLowerInvariant() }, Addr);
        Assert.Equal(new[] { Ble180F.ToLowerInvariant(), BleDev.ToLowerInvariant() }, ble);
    }

    [Fact]
    public void AddressWithSeparators_Accepted()
    {
        var r = PnpNodeSelector.OrderCandidates(new[] { Dev, Hfp111E }, "00:11:22:aa:bb:cc");
        Assert.Equal(new[] { Hfp111E, Dev }, r);
    }
}
