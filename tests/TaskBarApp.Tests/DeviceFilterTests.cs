using TaskBarApp.Core;
using TaskBarApp.Models;

namespace TaskBarApp.Tests;

public class DeviceFilterTests
{
    private static readonly DateTimeOffset T = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static DeviceState D(string id, string name, bool hasUpdate = true)
        => new(id, name, hasUpdate ? 50 : null, ConnectionState.Connected, hasUpdate ? T : null, hasUpdate ? "PnP" : null);

    [Fact]
    public void EmptyTargets_ReturnsOnlyDevicesWithLastUpdated_SortedByNameIgnoringCase()
    {
        var all = new[]
        {
            D("000000000001", "zebra"),
            D("000000000002", "Apple"),
            D("000000000003", "hidden", hasUpdate: false),
            D("000000000004", "banana"),
        };
        var result = DeviceFilter.Apply(all, new List<string>());
        Assert.Equal(new[] { "Apple", "banana", "zebra" }, result.Select(d => d.Name).ToArray());
    }

    [Fact]
    public void Targets_MatchByAddress_WithVariousFormats()
    {
        var all = new[] { D("001122AABBCC", "Mouse"), D("112233445566", "Kbd") };
        foreach (string t in new[] { "001122AABBCC", "00:11:22:AA:BB:CC", "00-11-22-aa-bb-cc", "001122aabbcc" })
        {
            var result = DeviceFilter.Apply(all, new List<string> { t });
            Assert.Equal("001122AABBCC", Assert.Single(result).DeviceId);
        }
    }

    [Fact]
    public void Targets_MatchByName_IgnoringCase_ExactOnly()
    {
        var all = new[] { D("000000000001", "MX Master"), D("000000000002", "MX Master 2") };
        var result = DeviceFilter.Apply(all, new List<string> { "mx master" });
        Assert.Equal("000000000001", Assert.Single(result).DeviceId);
    }

    [Fact]
    public void Targets_FollowConfiguredOrder()
    {
        var all = new[] { D("000000000001", "A"), D("000000000002", "B"), D("000000000003", "C") };
        var result = DeviceFilter.Apply(all, new List<string> { "C", "000000000001", "B" });
        Assert.Equal(new[] { "C", "A", "B" }, result.Select(d => d.Name).ToArray());
    }

    [Fact]
    public void Targets_DuplicatesExcluded()
    {
        var all = new[] { D("001122AABBCC", "Mouse") };
        var result = DeviceFilter.Apply(all, new List<string> { "Mouse", "00:11:22:AA:BB:CC", "mouse" });
        Assert.Single(result);
    }

    [Fact]
    public void Targets_NonexistentIgnored()
    {
        var all = new[] { D("001122AABBCC", "Mouse") };
        var result = DeviceFilter.Apply(all, new List<string> { "Nope", "FFFFFFFFFFFF", "Mouse" });
        Assert.Equal("Mouse", Assert.Single(result).Name);
    }

    [Fact]
    public void Targets_IncludeDevicesWithoutLastUpdated()
    {
        var all = new[] { D("000000000001", "Off", hasUpdate: false) };
        var result = DeviceFilter.Apply(all, new List<string> { "Off" });
        Assert.Single(result);
    }
}
