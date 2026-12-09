using TaskBarApp.Models;
using TaskBarApp.Providers;

namespace TaskBarApp.Tests;

public class ConnectionTrackerTests
{
    private const string Addr = "001122AABBCC";
    private const string Other = "112233445566";
    private const ConnectionState C = ConnectionState.Connected;
    private const ConnectionState D = ConnectionState.Disconnected;
    private const ConnectionState U = ConnectionState.Unknown;

    [Fact]
    public void Aggregate_ConnectedAndDisconnected_IsConnected()
        => Assert.Equal(C, BluetoothConnectionWatcher.AggregateConnection(new[] { C, D }));

    [Fact]
    public void Aggregate_AllDisconnected_IsDisconnected()
        => Assert.Equal(D, BluetoothConnectionWatcher.AggregateConnection(new[] { D, D }));

    [Fact]
    public void Aggregate_UnknownAndDisconnected_IsUnknown()
        => Assert.Equal(U, BluetoothConnectionWatcher.AggregateConnection(new[] { U, D }));

    [Fact]
    public void Aggregate_Empty_IsUnknown()
        => Assert.Equal(U, BluetoothConnectionWatcher.AggregateConnection(Array.Empty<ConnectionState>()));

    [Fact]
    public void Aggregate_UnknownAndConnected_IsConnected()
        => Assert.Equal(C, BluetoothConnectionWatcher.AggregateConnection(new[] { U, C }));

    [Fact]
    public void Upsert_FirstEntry_IsAdded()
    {
        var t = new ConnectionTracker();
        var e = t.Upsert("aep1", Addr, "Mouse", C);
        Assert.NotNull(e);
        Assert.Equal(DeviceChangeKind.Added, e!.Kind);
        Assert.Equal(C, e.Connection);
        Assert.Equal(Addr, e.DeviceId);
        Assert.Equal("Mouse", e.Name);
    }

    [Fact]
    public void Upsert_SecondEntrySameAddress_NoChange_ReturnsNull()
    {
        var t = new ConnectionTracker();
        t.Upsert("aep1", Addr, "Mouse", C);
        Assert.Null(t.Upsert("aep2", Addr, "Mouse", D));
    }

    [Fact]
    public void Upsert_SecondEntryChangesAggregate_ReturnsUpdated()
    {
        var t = new ConnectionTracker();
        t.Upsert("aep1", Addr, "Mouse", D);
        var e = t.Upsert("aep2", Addr, "Mouse", C);
        Assert.NotNull(e);
        Assert.Equal(DeviceChangeKind.Updated, e!.Kind);
        Assert.Equal(C, e.Connection);
    }

    [Fact]
    public void UpdateConnection_OtherEntry_KeepsAggregate_ThenFirstDisconnect_Updates()
    {
        var t = new ConnectionTracker();
        t.Upsert("aep1", Addr, "Mouse", C);
        t.Upsert("aep2", Addr, "Mouse", D);

        Assert.Null(t.UpdateConnection("aep2", D));
        var e = t.UpdateConnection("aep1", D);
        Assert.NotNull(e);
        Assert.Equal(DeviceChangeKind.Updated, e!.Kind);
        Assert.Equal(D, e.Connection);
    }

    [Fact]
    public void UpdateConnection_UnknownMixed_BecomesUnknown()
    {
        var t = new ConnectionTracker();
        t.Upsert("aep1", Addr, "Mouse", D);
        t.Upsert("aep2", Addr, "Mouse", D);
        var e = t.UpdateConnection("aep2", U);
        Assert.NotNull(e);
        Assert.Equal(DeviceChangeKind.Updated, e!.Kind);
        Assert.Equal(U, e.Connection);
    }

    [Fact]
    public void UpdateConnection_UnknownAepId_ReturnsNull()
        => Assert.Null(new ConnectionTracker().UpdateConnection("nope", C));

    [Fact]
    public void UpdateConnection_SameValue_ReturnsNull()
    {
        var t = new ConnectionTracker();
        t.Upsert("aep1", Addr, "Mouse", C);
        Assert.Null(t.UpdateConnection("aep1", C));
    }

    [Fact]
    public void Remove_UnknownAepId_ReturnsNull()
        => Assert.Null(new ConnectionTracker().Remove("nope"));

    [Fact]
    public void Remove_ConnectedLeavesDisconnected_ReturnsUpdatedDisconnected()
    {
        var t = new ConnectionTracker();
        t.Upsert("aep1", Addr, "Mouse", C);
        t.Upsert("aep2", Addr, "Mouse", D);
        var e = t.Remove("aep1");
        Assert.NotNull(e);
        Assert.Equal(DeviceChangeKind.Updated, e!.Kind);
        Assert.Equal(D, e.Connection);
    }

    [Fact]
    public void Remove_BleSideWhileClassicConnected_KeepsAddressConnected()
    {
        var t = new ConnectionTracker();
        t.Upsert("classic", Addr, "Mouse", C);
        t.Upsert("ble", Addr, "Mouse", C);
        var e = t.Remove("ble");
        Assert.True(e is null || (e.Connection == C && e.Kind != DeviceChangeKind.Removed));
    }

    [Fact]
    public void Remove_DisconnectedWhileOtherConnected_ReturnsNull()
    {
        var t = new ConnectionTracker();
        t.Upsert("aep1", Addr, "Mouse", D);
        t.Upsert("aep2", Addr, "Mouse", C);
        Assert.Null(t.Remove("aep1"));
    }

    [Fact]
    public void Remove_AllEntries_ReturnsRemovedDisconnected()
    {
        var t = new ConnectionTracker();
        t.Upsert("aep1", Addr, "Mouse", C);
        t.Upsert("aep2", Addr, "Mouse", D);
        t.Remove("aep1");
        var e = t.Remove("aep2");
        Assert.NotNull(e);
        Assert.Equal(DeviceChangeKind.Removed, e!.Kind);
        Assert.Equal(D, e.Connection);
        Assert.Equal(Addr, e.DeviceId);
    }

    [Fact]
    public void Remove_ThenUpsertAgain_IsAddedAgain()
    {
        var t = new ConnectionTracker();
        t.Upsert("aep1", Addr, "Mouse", C);
        t.Remove("aep1");
        Assert.Equal(DeviceChangeKind.Added, t.Upsert("aep1", Addr, "Mouse", C)!.Kind);
    }

    [Fact]
    public void Name_IsNonEmptyNameOfAddress_OrNull()
    {
        var t = new ConnectionTracker();
        Assert.Null(t.Upsert("aep1", Addr, "", C)!.Name);
        var e = t.Upsert("aep2", Addr, "Mouse", D);
        Assert.Null(e); // 集約値は変わらない
        var upd = t.UpdateConnection("aep1", D);
        Assert.Equal("Mouse", upd!.Name);
    }

    [Fact]
    public void DifferentAddresses_AreIndependent()
    {
        var t = new ConnectionTracker();
        t.Upsert("aep1", Addr, "Mouse", C);
        var added = t.Upsert("aep2", Other, "Keyboard", D);
        Assert.Equal(DeviceChangeKind.Added, added!.Kind);
        Assert.Equal(D, added.Connection);

        var e = t.UpdateConnection("aep2", C);
        Assert.Equal(Other, e!.DeviceId);
        Assert.Equal(C, e.Connection);

        var removed = t.Remove("aep1");
        Assert.Equal(Addr, removed!.DeviceId);
        Assert.Equal(DeviceChangeKind.Removed, removed.Kind);
        Assert.Null(t.UpdateConnection("aep2", C));
    }
}
