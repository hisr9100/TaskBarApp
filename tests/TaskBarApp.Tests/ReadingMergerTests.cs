using TaskBarApp.Core;
using TaskBarApp.Models;

namespace TaskBarApp.Tests;

public class ReadingMergerTests
{
    private static readonly DateTimeOffset T1 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T2 = new(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T3 = new(2026, 1, 3, 0, 0, 0, TimeSpan.Zero);

    private static BatteryReading R(string id, string name, int? pct, ConnectionState c, DateTimeOffset at, string src, DateTimeOffset? st = null)
        => new(id, name, pct, c, at, src, st);

    [Fact]
    public void Merge_EmptyInput_ReturnsEmpty()
    {
        Assert.Empty(ReadingMerger.Merge(Array.Empty<BatteryReading>()));
    }

    [Fact]
    public void Merge_GroupsByDeviceIdIgnoringCase()
    {
        var result = ReadingMerger.Merge(new[]
        {
            R("AABBCCDDEEFF", "X", 50, ConnectionState.Connected, T1, "PnP"),
            R("aabbccddeeff", "X", 60, ConnectionState.Connected, T2, "GATT"),
            R("112233445566", "Y", 10, ConnectionState.Connected, T1, "PnP"),
        });
        Assert.Equal(2, result.Count);
        Assert.Equal("AABBCCDDEEFF", result[0].DeviceId);
        Assert.Equal("112233445566", result[1].DeviceId);
    }

    [Fact]
    public void Merge_TakesFirstNonNullBattery_WithMatchingMetadata()
    {
        var result = ReadingMerger.Merge(new[]
        {
            R("A", "N", null, ConnectionState.Connected, T1, "PnP"),
            R("A", "N", 40, ConnectionState.Connected, T2, "GATT", T3),
            R("A", "N", 90, ConnectionState.Connected, T1, "Other"),
        }).Single();
        Assert.Equal(40, result.BatteryPercent);
        Assert.Equal("GATT", result.Source);
        Assert.Equal(T2, result.RetrievedAt);
        Assert.Equal(T3, result.SourceTimestamp);
    }

    [Fact]
    public void Merge_AllBatteryNull_UsesFirst()
    {
        var result = ReadingMerger.Merge(new[]
        {
            R("A", "N", null, ConnectionState.Unknown, T1, "PnP"),
            R("A", "N", null, ConnectionState.Unknown, T2, "GATT"),
        }).Single();
        Assert.Null(result.BatteryPercent);
        Assert.Equal("PnP", result.Source);
        Assert.Equal(T1, result.RetrievedAt);
    }

    [Fact]
    public void Merge_NameIsFirstNonEmpty()
    {
        var result = ReadingMerger.Merge(new[]
        {
            R("A", "", 10, ConnectionState.Connected, T1, "PnP"),
            R("A", "  ", 10, ConnectionState.Connected, T1, "PnP"),
            R("A", "Mouse", 10, ConnectionState.Connected, T1, "PnP"),
            R("A", "Other", 10, ConnectionState.Connected, T1, "PnP"),
        }).Single();
        Assert.Equal("Mouse", result.Name);
    }

    [Theory]
    [InlineData(ConnectionState.Unknown, ConnectionState.Connected, ConnectionState.Disconnected, ConnectionState.Connected)]
    [InlineData(ConnectionState.Disconnected, ConnectionState.Unknown, ConnectionState.Unknown, ConnectionState.Disconnected)]
    [InlineData(ConnectionState.Unknown, ConnectionState.Unknown, ConnectionState.Unknown, ConnectionState.Unknown)]
    [InlineData(ConnectionState.Disconnected, ConnectionState.Disconnected, ConnectionState.Connected, ConnectionState.Connected)]
    public void Merge_ConnectionPriority(ConnectionState a, ConnectionState b, ConnectionState c, ConnectionState expected)
    {
        var result = ReadingMerger.Merge(new[]
        {
            R("A", "N", null, a, T1, "p"),
            R("A", "N", null, b, T1, "p"),
            R("A", "N", null, c, T1, "p"),
        }).Single();
        Assert.Equal(expected, result.Connection);
    }

    [Fact]
    public void Apply_WatcherConnectionTakesPriority()
    {
        var merged = R("A", "N", 50, ConnectionState.Connected, T1, "PnP");
        Assert.Equal(ConnectionState.Disconnected, ReadingMerger.Apply(null, merged, ConnectionState.Disconnected).Connection);
        Assert.Equal(ConnectionState.Connected, ReadingMerger.Apply(null, merged, null).Connection);
    }

    [Fact]
    public void Apply_PreviousConnected_MergedUnknown_NoWatcher_KeepsConnected()
    {
        var previous = new DeviceState("A", "N", 70, ConnectionState.Connected, T1, "PnP");
        var merged = R("A", "N", 50, ConnectionState.Unknown, T2, "PnP");
        Assert.Equal(ConnectionState.Connected, ReadingMerger.Apply(previous, merged, null).Connection);
    }

    [Fact]
    public void Apply_NoPrevious_MergedUnknown_NoWatcher_IsUnknown()
    {
        var merged = R("A", "N", 50, ConnectionState.Unknown, T2, "PnP");
        Assert.Equal(ConnectionState.Unknown, ReadingMerger.Apply(null, merged, null).Connection);
    }

    [Fact]
    public void Apply_WithBattery_UsesSourceTimestampThenRetrievedAt()
    {
        var withTs = R("A", "N", 50, ConnectionState.Connected, T1, "PnP", T3);
        var s1 = ReadingMerger.Apply(null, withTs, null);
        Assert.Equal(50, s1.BatteryPercent);
        Assert.Equal(T3, s1.LastUpdated);
        Assert.Equal("PnP", s1.Source);

        var noTs = R("A", "N", 50, ConnectionState.Connected, T2, "GATT");
        var s2 = ReadingMerger.Apply(null, noTs, null);
        Assert.Equal(T2, s2.LastUpdated);
        Assert.Equal("GATT", s2.Source);
    }

    [Fact]
    public void Apply_NoBattery_KeepsPreviousLastUpdatedAndSource_ButNullPercent()
    {
        var previous = new DeviceState("A", "N", 70, ConnectionState.Connected, T1, "PnP");
        var merged = R("A", "N", null, ConnectionState.Connected, T2, "GATT");
        var s = ReadingMerger.Apply(previous, merged, null);
        Assert.Null(s.BatteryPercent);
        Assert.Equal(T1, s.LastUpdated);
        Assert.Equal("PnP", s.Source);
    }

    [Fact]
    public void Apply_NoBatteryNoPrevious_LastUpdatedAndSourceNull()
    {
        var s = ReadingMerger.Apply(null, R("A", "N", null, ConnectionState.Unknown, T2, "PnP"), null);
        Assert.Null(s.BatteryPercent);
        Assert.Null(s.LastUpdated);
        Assert.Null(s.Source);
    }
}
