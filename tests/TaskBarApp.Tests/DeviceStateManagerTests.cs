using TaskBarApp.Core;
using TaskBarApp.Models;
using TaskBarApp.Providers;
using TaskBarApp.Settings;

namespace TaskBarApp.Tests;

public class DeviceStateManagerTests
{
    private static readonly DateTimeOffset T = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private const string Mouse = "001122AABBCC";

    private sealed class FakeProvider : IBatteryProvider
    {
        private readonly Func<IReadOnlyList<BatteryReading>> _get;
        public FakeProvider(string name, Func<IReadOnlyList<BatteryReading>> get) { Name = name; _get = get; }
        public string Name { get; }
        public int Calls { get; private set; }
        public bool Disposed { get; private set; }
        public Task<IReadOnlyList<BatteryReading>> GetBatteryLevelsAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(_get());
        }
    }

    private sealed class DisposableFakeProvider : IBatteryProvider, IDisposable
    {
        public string Name => "PnP";
        public bool Disposed { get; private set; }
        public Task<IReadOnlyList<BatteryReading>> GetBatteryLevelsAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<BatteryReading>>(Array.Empty<BatteryReading>());
        public void Dispose() => Disposed = true;
    }

    private sealed class ThrowingProvider : IBatteryProvider
    {
        public string Name => "Bad";
        public Task<IReadOnlyList<BatteryReading>> GetBatteryLevelsAsync(CancellationToken cancellationToken)
            => throw new InvalidOperationException("boom");
    }

    private sealed class FakeChangeSource : IDeviceChangeSource
    {
        public event EventHandler<DeviceChangedEventArgs>? DeviceChanged;
        public int DisposeCount { get; private set; }
        public void Start() { }
        public void Stop() { }
        public void Dispose() => DisposeCount++;
        public void Raise(DeviceChangedEventArgs e) => DeviceChanged?.Invoke(this, e);
        public bool HasSubscribers => DeviceChanged is not null;
    }

    private static BatteryReading R(string id, string name, int? pct, ConnectionState c = ConnectionState.Connected, string src = "PnP")
        => new(id, name, pct, c, T, src);

    private static FakeProvider P(string name, params BatteryReading[] rs) => new(name, () => rs);

    private static DeviceStateManager Make(IBatteryProvider[] providers, FakeChangeSource? cs = null, AppSettings? settings = null, TimeProvider? tp = null)
        => new(providers, cs, settings ?? new AppSettings(), tp);

    [Fact]
    public async Task Refresh_RaisesStatesChangedOnce_AndSnapshotHasContent()
    {
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", 80)) });
        int count = 0;
        IReadOnlyList<DeviceState>? got = null;
        m.StatesChanged += (_, e) => { count++; got = e.States; };

        await m.RefreshNowAsync();

        Assert.Equal(1, count);
        var state = Assert.Single(m.GetSnapshot());
        Assert.Equal(Mouse, state.DeviceId);
        Assert.Equal("Mouse", state.Name);
        Assert.Equal(80, state.BatteryPercent);
        Assert.Equal(ConnectionState.Connected, state.Connection);
        Assert.Equal(T, state.LastUpdated);
        Assert.Equal("PnP", state.Source);
        Assert.Equal(state, Assert.Single(got!));
    }

    [Fact]
    public async Task Refresh_NoChange_DoesNotRaiseSecondTime()
    {
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", 80)) });
        int count = 0;
        m.StatesChanged += (_, _) => count++;

        await m.RefreshNowAsync();
        await m.RefreshNowAsync();

        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Refresh_ValueChange_RaisesAgain()
    {
        int pct = 80;
        var p = new FakeProvider("PnP", () => new[] { R(Mouse, "Mouse", pct) });
        using var m = Make(new IBatteryProvider[] { p });
        int count = 0;
        m.StatesChanged += (_, _) => count++;

        await m.RefreshNowAsync();
        pct = 70;
        await m.RefreshNowAsync();

        Assert.Equal(2, count);
        Assert.Equal(70, m.GetSnapshot().Single().BatteryPercent);
    }

    [Fact]
    public async Task Snapshot_RespectsTargetDevices()
    {
        var settings = new AppSettings { TargetDevices = new List<string> { "Keyboard" } };
        using var m = Make(new IBatteryProvider[]
        {
            P("PnP", R(Mouse, "Mouse", 80), R("112233445566", "Keyboard", 40)),
        }, null, settings);

        await m.RefreshNowAsync();

        Assert.Equal("Keyboard", Assert.Single(m.GetSnapshot()).Name);
    }

    [Fact]
    public async Task DeviceChanged_UpdatesKnownDeviceConnection_AndRaises()
    {
        var cs = new FakeChangeSource();
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", 80, ConnectionState.Connected)) }, cs);
        await m.RefreshNowAsync();

        int count = 0;
        m.StatesChanged += (_, _) => count++;

        cs.Raise(new DeviceChangedEventArgs(Mouse, "Mouse", ConnectionState.Disconnected, DeviceChangeKind.Updated));

        Assert.Equal(1, count);
        Assert.Equal(ConnectionState.Disconnected, m.GetKnownDevices().Single().Connection);
        Assert.Empty(m.GetSnapshot());
    }

    [Fact]
    public async Task DeviceChanged_RemovedKind_MarksDisconnected()
    {
        var cs = new FakeChangeSource();
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", 80)) }, cs);
        await m.RefreshNowAsync();

        cs.Raise(new DeviceChangedEventArgs(Mouse, null, ConnectionState.Unknown, DeviceChangeKind.Removed));

        Assert.Equal(ConnectionState.Disconnected, m.GetKnownDevices().Single().Connection);
        Assert.Empty(m.GetSnapshot());
    }

    [Fact]
    public async Task DeviceChanged_UnknownDevice_DoesNotRaise()
    {
        var cs = new FakeChangeSource();
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", 80)) }, cs);
        await m.RefreshNowAsync();
        int count = 0;
        m.StatesChanged += (_, _) => count++;

        cs.Raise(new DeviceChangedEventArgs("FFFFFFFFFFFF", "X", ConnectionState.Connected, DeviceChangeKind.Added));

        Assert.Equal(0, count);
    }

    [Fact]
    public async Task ProviderThrowing_DoesNotBreak_OtherProviderResultsApplied()
    {
        using var m = Make(new IBatteryProvider[]
        {
            new ThrowingProvider(),
            P("PnP", R(Mouse, "Mouse", 55)),
        });

        await m.RefreshNowAsync();

        Assert.Equal(55, Assert.Single(m.GetSnapshot()).BatteryPercent);
    }

    [Fact]
    public async Task Gatt_CalledWhenEnabledAndSomeDeviceHasNullBattery()
    {
        var gatt = P("GATT", R(Mouse, "Mouse", 33, src: "GATT"));
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", null)), gatt });

        await m.RefreshNowAsync();

        Assert.Equal(1, gatt.Calls);
        var s = Assert.Single(m.GetSnapshot());
        Assert.Equal(33, s.BatteryPercent);
        Assert.Equal("GATT", s.Source);
    }

    [Fact]
    public async Task Gatt_NotCalledWhenFallbackDisabled()
    {
        var gatt = P("GATT", R(Mouse, "Mouse", 33, src: "GATT"));
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", null)), gatt },
            null, new AppSettings { EnableGattFallback = false });

        await m.RefreshNowAsync();

        Assert.Equal(0, gatt.Calls);
    }

    [Fact]
    public async Task Gatt_NotCalledWhenAllDevicesHaveBattery()
    {
        var gatt = P("GATT");
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", 10)), gatt });

        await m.RefreshNowAsync();

        Assert.Equal(0, gatt.Calls);
    }

    [Fact]
    public async Task Dispose_Twice_IsSafe_DisposesChangeSourceOnce_NotProviders()
    {
        var cs = new FakeChangeSource();
        var provider = new DisposableFakeProvider();
        var m = Make(new IBatteryProvider[] { provider }, cs);

        m.Dispose();
        m.Dispose();

        Assert.Equal(1, cs.DisposeCount);
        Assert.False(provider.Disposed);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task RefreshAfterDispose_DoesNothing()
    {
        var p = P("PnP", R(Mouse, "Mouse", 80));
        var m = Make(new IBatteryProvider[] { p });
        int count = 0;
        m.StatesChanged += (_, _) => count++;

        m.Dispose();
        await m.RefreshNowAsync();

        Assert.Equal(0, p.Calls);
        Assert.Equal(0, count);
        Assert.Empty(m.GetSnapshot());
    }

    private static DeviceChangedEventArgs Ev(ConnectionState c, DeviceChangeKind k = DeviceChangeKind.Updated)
        => new(Mouse, "Mouse", c, k);

    [Fact]
    public async Task Refresh_KnownProviderConnection_OverridesWatcher_AndDiscardsIt()
    {
        var cs = new FakeChangeSource();
        var conn = ConnectionState.Connected;
        var p = new FakeProvider("PnP", () => new[] { R(Mouse, "Mouse", 80, conn) });
        using var m = Make(new IBatteryProvider[] { p }, cs);
        await m.RefreshNowAsync();

        cs.Raise(Ev(ConnectionState.Disconnected));
        Assert.Equal(ConnectionState.Disconnected, m.GetKnownDevices().Single().Connection);
        Assert.Empty(m.GetSnapshot());

        await m.RefreshNowAsync();
        Assert.Equal(ConnectionState.Connected, m.GetSnapshot().Single().Connection);

        conn = ConnectionState.Unknown;
        await m.RefreshNowAsync();
        // 監視値は破棄済みで、取得結果が Unknown なので前回の Connected を引き継ぐ。
        Assert.Equal(ConnectionState.Connected, m.GetSnapshot().Single().Connection);
    }

    [Fact]
    public void Default_AppSettings_EnableGattFallback_IsTrue()
        => Assert.True(new AppSettings().EnableGattFallback);

    [Fact]
    public async Task Gatt_Called_WhenPnpReturnsEmpty()
    {
        var gatt = P("GATT", R(Mouse, "Mouse", 33, src: "GATT"));
        using var m = Make(new IBatteryProvider[] { P("PnP"), gatt });

        await m.RefreshNowAsync();

        Assert.Equal(1, gatt.Calls);
        Assert.Equal(33, Assert.Single(m.GetSnapshot()).BatteryPercent);
    }

    [Fact]
    public async Task Gatt_NotCalled_WhenPnpReturnsEmptyAndFallbackDisabled()
    {
        var gatt = P("GATT", R(Mouse, "Mouse", 33, src: "GATT"));
        using var m = Make(new IBatteryProvider[] { P("PnP"), gatt },
            null, new AppSettings { EnableGattFallback = false });

        await m.RefreshNowAsync();

        Assert.Equal(0, gatt.Calls);
        Assert.Empty(m.GetSnapshot());
    }

    [Fact]
    public async Task Gatt_Called_WhenPnpThrows()
    {
        var gatt = P("GATT", R(Mouse, "Mouse", 33, src: "GATT"));
        var pnp = new FakeProvider("PnP", () => throw new InvalidOperationException("boom"));
        using var m = Make(new IBatteryProvider[] { pnp, gatt });

        await m.RefreshNowAsync();

        Assert.Equal(1, gatt.Calls);
        Assert.Equal(33, Assert.Single(m.GetSnapshot()).BatteryPercent);
    }

    [Fact]
    public async Task Refresh_UnknownProviderConnection_UsesWatcherValue()
    {
        var cs = new FakeChangeSource();
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", 80, ConnectionState.Unknown)) }, cs);
        await m.RefreshNowAsync();

        cs.Raise(Ev(ConnectionState.Disconnected));
        await m.RefreshNowAsync();

        Assert.Equal(ConnectionState.Disconnected, m.GetKnownDevices().Single().Connection);
        Assert.Empty(m.GetSnapshot());
    }

    [Fact]
    public async Task Refresh_WatcherEventDuringProviderCall_BeatsProviderResult()
    {
        var cs = new FakeChangeSource();
        var p = new FakeProvider("PnP", () =>
        {
            cs.Raise(Ev(ConnectionState.Disconnected));
            return new[] { R(Mouse, "Mouse", 80, ConnectionState.Connected) };
        });
        using var m = Make(new IBatteryProvider[] { p }, cs);

        await m.RefreshNowAsync();

        Assert.Equal(ConnectionState.Disconnected, m.GetKnownDevices().Single().Connection);
        Assert.Empty(m.GetSnapshot());
    }

    [Fact]
    public async Task Gatt_NotCalled_WhenNullBatteryButDisconnected()
    {
        var gatt = P("GATT", R(Mouse, "Mouse", 33, src: "GATT"));
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", null, ConnectionState.Disconnected)), gatt });

        await m.RefreshNowAsync();

        Assert.Equal(0, gatt.Calls);
    }

    [Fact]
    public async Task Gatt_Called_WhenNullBatteryAndConnected()
    {
        var gatt = P("GATT", R(Mouse, "Mouse", 33, src: "GATT"));
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", null, ConnectionState.Connected)), gatt });

        await m.RefreshNowAsync();

        Assert.Equal(1, gatt.Calls);
    }

    [Fact]
    public async Task Gatt_Called_WhenUnknownConnectionButWatcherSaysConnected()
    {
        var cs = new FakeChangeSource();
        var gatt = P("GATT", R(Mouse, "Mouse", 33, src: "GATT"));
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", null, ConnectionState.Unknown)), gatt }, cs);

        cs.Raise(Ev(ConnectionState.Connected, DeviceChangeKind.Added));
        await m.RefreshNowAsync();

        Assert.Equal(1, gatt.Calls);
    }

    [Fact]
    public async Task Gatt_NotCalled_WhenUnknownConnectionAndNoWatcherValue()
    {
        var gatt = P("GATT", R(Mouse, "Mouse", 33, src: "GATT"));
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", null, ConnectionState.Unknown)), gatt });

        await m.RefreshNowAsync();

        Assert.Equal(0, gatt.Calls);
    }

    [Theory]
    [InlineData(10_000_000, 86400)]
    [InlineData(0, 10)]
    [InlineData(-5, 10)]
    [InlineData(60, 60)]
    [InlineData(10, 10)]
    [InlineData(86400, 86400)]
    [InlineData(int.MaxValue, 86400)]
    public void ClampRefreshIntervalSeconds_Clamps(int input, int expected)
        => Assert.Equal(expected, DeviceStateManager.ClampRefreshIntervalSeconds(input));

    [Fact]
    public async Task ApplySettings_ShowNoDevices_RaisesAndEmptiesSnapshot_ThenRestores()
    {
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", 80)) });
        await m.RefreshNowAsync();
        var events = new List<IReadOnlyList<DeviceState>>();
        m.StatesChanged += (_, e) => events.Add(e.States);

        m.ApplySettings(new AppSettings { ShowNoDevices = true });
        Assert.Single(events);
        Assert.Empty(events[0]);
        Assert.Empty(m.GetSnapshot());

        m.ApplySettings(new AppSettings { ShowNoDevices = false });
        Assert.Equal(2, events.Count);
        Assert.Single(events[1]);
        Assert.Single(m.GetSnapshot());
    }

    [Fact]
    public async Task ApplySettings_NoChange_DoesNotRaise()
    {
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", 80)) });
        await m.RefreshNowAsync();
        int count = 0;
        m.StatesChanged += (_, _) => count++;
        m.ApplySettings(new AppSettings());
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task ApplySettings_MutatingPassedInstanceLater_HasNoEffect()
    {
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", 80)) });
        await m.RefreshNowAsync();
        var s = new AppSettings();
        m.ApplySettings(s);
        s.ShowNoDevices = true;
        s.TargetDevices.Add("Nope");
        Assert.Single(m.GetSnapshot());
    }

    [Fact]
    public void ApplySettings_Null_Throws()
    {
        using var m = Make(Array.Empty<IBatteryProvider>());
        Assert.Throws<ArgumentNullException>(() => m.ApplySettings(null!));
    }

    [Fact]
    public async Task ApplySettings_ChangingTargets_ChangesFiltering()
    {
        const string Kbd = "112233445566";
        using var m = Make(new IBatteryProvider[] { P("PnP", R(Mouse, "Mouse", 80), R(Kbd, "Kbd", 70)) });
        await m.RefreshNowAsync();
        Assert.Equal(2, m.GetSnapshot().Count);

        m.ApplySettings(new AppSettings { TargetDevices = new List<string> { "kbd" } });
        Assert.Equal(Kbd, Assert.Single(m.GetSnapshot()).DeviceId);

        m.ApplySettings(new AppSettings { TargetDevices = new List<string> { "00:11:22:AA:BB:CC" } });
        Assert.Equal(Mouse, Assert.Single(m.GetSnapshot()).DeviceId);
    }

    [Fact]
    public async Task GetKnownDevices_IncludesDisconnected_SortedByNameIgnoringCase_ExcludesNoReading()
    {
        using var m = Make(new IBatteryProvider[]
        {
            P("PnP",
                R("000000000001", "zebra", 10),
                R("000000000002", "Apple", 20, ConnectionState.Disconnected),
                R("000000000003", "banana", 30)),
        });
        await m.RefreshNowAsync();
        Assert.Equal(new[] { "Apple", "banana", "zebra" }, m.GetKnownDevices().Select(d => d.Name).ToArray());
        Assert.Equal(2, m.GetSnapshot().Count);
    }

    [Fact]
    public void GetKnownDevices_BeforeAnyReading_IsEmpty()
    {
        using var m = Make(Array.Empty<IBatteryProvider>());
        Assert.Empty(m.GetKnownDevices());
    }

    private static async Task WaitUntilAsync(Func<bool> cond, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!cond())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new Xunit.Sdk.XunitException("Timed out waiting for: " + what);
            }

            await Task.Delay(10);
        }
    }

    private static async Task<(DeviceStateManager M, FakeProvider P, Microsoft.Extensions.Time.Testing.FakeTimeProvider Tp)> StartedAsync(int intervalSeconds)
    {
        var tp = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var p = P("PnP", R(Mouse, "Mouse", 80));
        var m = Make(new IBatteryProvider[] { p }, null, new AppSettings { RefreshIntervalSeconds = intervalSeconds }, tp);
        m.Start();
        await WaitUntilAsync(() => m.CurrentRefreshPeriod is not null, "loop timer created");
        await WaitUntilAsync(() => p.Calls >= 1, "initial refresh");
        return (m, p, tp);
    }

    [Fact]
    public async Task ApplySettings_ShorterInterval_TicksAtNewInterval()
    {
        var (m, p, tp) = await StartedAsync(300);
        using (m)
        {
            Assert.Equal(TimeSpan.FromSeconds(300), m.CurrentRefreshPeriod);
            int before = p.Calls;

            m.ApplySettings(new AppSettings { RefreshIntervalSeconds = 10 });
            Assert.Equal(TimeSpan.FromSeconds(10), m.CurrentRefreshPeriod);

            tp.Advance(TimeSpan.FromSeconds(10));
            await WaitUntilAsync(() => p.Calls > before, "tick at new interval");
        }
    }

    [Fact]
    public async Task ApplySettings_LongerInterval_DoesNotTickAtOldInterval()
    {
        var (m, p, tp) = await StartedAsync(10);
        using (m)
        {
            int before = p.Calls;

            m.ApplySettings(new AppSettings { RefreshIntervalSeconds = 60 });
            Assert.Equal(TimeSpan.FromSeconds(60), m.CurrentRefreshPeriod);

            tp.Advance(TimeSpan.FromSeconds(10));
            await Task.Delay(200);
            Assert.Equal(before, p.Calls);

            tp.Advance(TimeSpan.FromSeconds(50));
            await WaitUntilAsync(() => p.Calls > before, "tick at new longer interval");
        }
    }

    [Fact]
    public async Task ApplySettings_SameInterval_DoesNotRestartTimer()
    {
        var (m, p, tp) = await StartedAsync(60);
        using (m)
        {
            int before = p.Calls;

            tp.Advance(TimeSpan.FromSeconds(30));
            m.ApplySettings(new AppSettings { RefreshIntervalSeconds = 60 });
            Assert.Equal(TimeSpan.FromSeconds(60), m.CurrentRefreshPeriod);
            tp.Advance(TimeSpan.FromSeconds(30));

            await WaitUntilAsync(() => p.Calls > before, "tick without restart");
        }
    }

    [Fact]
    public async Task ApplySettings_ClampsInterval()
    {
        var (m, _, _) = await StartedAsync(60);
        using (m)
        {
            m.ApplySettings(new AppSettings { RefreshIntervalSeconds = 1 });
            Assert.Equal(TimeSpan.FromSeconds(AppSettings.MinRefreshIntervalSeconds), m.CurrentRefreshPeriod);

            m.ApplySettings(new AppSettings { RefreshIntervalSeconds = int.MaxValue });
            Assert.Equal(TimeSpan.FromSeconds(SettingsStore.MaxRefreshIntervalSeconds), m.CurrentRefreshPeriod);
        }
    }

    [Fact]
    public async Task Dispose_ThenApplySettings_DoesNotThrow()
    {
        var (m, _, _) = await StartedAsync(60);
        m.Dispose();
        var ex = Record.Exception(() => m.ApplySettings(new AppSettings { RefreshIntervalSeconds = 10 }));
        Assert.Null(ex);
    }
}
