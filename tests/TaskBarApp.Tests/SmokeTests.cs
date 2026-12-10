using TaskBarApp.Models;
using TaskBarApp.Settings;

namespace TaskBarApp.Tests;

public class SmokeTests
{
    [Fact]
    public void BatteryReading_RetainsProperties()
    {
        var retrieved = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var sourceTs = new DateTimeOffset(2026, 1, 2, 3, 0, 0, TimeSpan.Zero);

        var r = new BatteryReading("001122AABBCC", "Mouse", 85, ConnectionState.Connected, retrieved, "PnP", sourceTs);

        Assert.Equal("001122AABBCC", r.DeviceId);
        Assert.Equal("Mouse", r.Name);
        Assert.Equal(85, r.BatteryPercent);
        Assert.Equal(ConnectionState.Connected, r.Connection);
        Assert.Equal(retrieved, r.RetrievedAt);
        Assert.Equal("PnP", r.Source);
        Assert.Equal(sourceTs, r.SourceTimestamp);
    }

    [Fact]
    public void BatteryReading_SourceTimestampOmitted_IsNull()
    {
        var r = new BatteryReading("001122AABBCC", "Mouse", null, ConnectionState.Unknown, DateTimeOffset.UtcNow, "GATT");

        Assert.Null(r.SourceTimestamp);
        Assert.Null(r.BatteryPercent);
    }

    [Fact]
    public void AppSettings_Defaults()
    {
        var s = new AppSettings();

        Assert.Equal(20, s.LowBatteryThreshold);
        Assert.Equal(60, s.RefreshIntervalSeconds);
        Assert.NotNull(s.TargetDevices);
        Assert.Empty(s.TargetDevices);
        Assert.True(s.EnableGattFallback);
        Assert.False(s.ShowNoDevices);
    }

    [Fact]
    public void AppSettings_Constants()
    {
        Assert.Equal(20, AppSettings.DefaultLowBatteryThreshold);
        Assert.Equal(60, AppSettings.DefaultRefreshIntervalSeconds);
        Assert.Equal(10, AppSettings.MinRefreshIntervalSeconds);
    }

    [Fact]
    public void DeviceStatesChangedEventArgs_RetainsStates()
    {
        var states = new List<DeviceState>
        {
            new("001122AABBCC", "Mouse", 50, ConnectionState.Connected, DateTimeOffset.UtcNow, "PnP"),
            new("112233445566", "Keyboard", null, ConnectionState.Disconnected, null, null),
        };

        var args = new DeviceStatesChangedEventArgs(states);

        Assert.Same(states, args.States);
        Assert.Equal(2, args.States.Count);
        Assert.Same(states[0], args.States[0]);
        Assert.Same(states[1], args.States[1]);
    }
}
