using System.Runtime.ExceptionServices;
using TaskBarApp.Core;
using TaskBarApp.Models;
using TaskBarApp.Settings;
using TaskBarApp.UI;
using Xunit;

namespace TaskBarApp.Tests;

public class TrayIconManagerNotificationTests
{
    private const string IdA = "001122AABBCC";
    private const string IdB = "001122AABBCD";
    private const string IdC = "001122AABBCE";
    private const string Title = "バッテリー残量が少なくなっています";

    private sealed class FakeManager : IDeviceStateManager
    {
        public IReadOnlyList<DeviceState> Snapshot { get; set; } = Array.Empty<DeviceState>();

        public List<AppSettings> AppliedSettings { get; } = new();

        public event EventHandler<DeviceStatesChangedEventArgs>? StatesChanged
        {
            add { }
            remove { }
        }

        public IReadOnlyList<DeviceState> GetSnapshot() => Snapshot;

        public IReadOnlyList<DeviceState> GetKnownDevices() => Snapshot;

        public void ApplySettings(AppSettings settings) => AppliedSettings.Add(settings);

        public void Start() { }

        public Task RefreshNowAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public void RequestRefresh() { }

        public void Dispose() { }
    }

    private sealed class NoopContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
    }

    private static DeviceState Dev(string id, string name, int? pct, ConnectionState c = ConnectionState.Connected) =>
        new(id, name, pct, c, null, null);

    private static void RunSta(Action action)
    {
        ExceptionDispatchInfo? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                captured = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        captured?.Throw();
    }

    private sealed class Harness : IDisposable
    {
        private readonly string _dir;

        public Harness(AppSettings? settings = null)
        {
            _dir = Path.Combine(Path.GetTempPath(), "TaskBarAppTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            Manager = new FakeManager();
            Settings = settings ?? new AppSettings { NotifyLowBattery = true };
            Tray = new TrayIconManager(Manager, Settings, new SettingsStore(Path.Combine(_dir, "settings.json")), new NoopContext());
            Tray.LowBatteryNotificationSink = (k, t, b) => Calls.Add((k, t, b));
        }

        public FakeManager Manager { get; }

        public AppSettings Settings { get; }

        public TrayIconManager Tray { get; }

        public List<(string Key, string Title, string Body)> Calls { get; } = new();

        public void Dispose()
        {
            try
            {
                Tray.Dispose();
            }
            finally
            {
                try
                {
                    Directory.Delete(_dir, true);
                }
                catch (IOException)
                {
                }
            }
        }
    }

    private static void WithHarness(Action<Harness> body, AppSettings? settings = null)
    {
        RunSta(() =>
        {
            using var h = new Harness(settings);
            body(h);
        });
    }

    private static AppSettings Settings(int threshold = 20, bool notify = true) =>
        new() { LowBatteryThreshold = threshold, NotifyLowBattery = notify };

    [Fact]
    public void Apply_SameSnapshotTwice_NotifiesOnce()
    {
        WithHarness(h =>
        {
            var states = new[] { Dev(IdA, "Sample Mouse", 10) };
            h.Tray.Apply(states);
            h.Tray.Apply(states);

            var call = Assert.Single(h.Calls);
            Assert.Equal(IdA, call.Key);
            Assert.Equal(Title, call.Title);
            Assert.Equal("Sample Mouse の残量が 10% です", call.Body);
        });
    }

    [Fact]
    public void Apply_MultipleLowDevices_NotifiesEachOnceWithOwnKey()
    {
        WithHarness(h =>
        {
            var states = new[]
            {
                Dev(IdA, "Sample Mouse", 10),
                Dev(IdB, "Sample Keyboard", 5),
                Dev(IdC, "Sample Earbuds", 90),
            };
            h.Tray.Apply(states);
            h.Tray.Apply(states);

            Assert.Equal(2, h.Calls.Count);
            Assert.Equal((IdA, "Sample Mouse の残量が 10% です"), (h.Calls[0].Key, h.Calls[0].Body));
            Assert.Equal((IdB, "Sample Keyboard の残量が 5% です"), (h.Calls[1].Key, h.Calls[1].Body));
            Assert.All(h.Calls, c => Assert.Equal(Title, c.Title));
        });
    }

    [Fact]
    public void SaveSettings_NotifyDisabled_NoNotification()
    {
        WithHarness(h =>
        {
            h.Manager.Snapshot = new[] { Dev(IdA, "Sample Mouse", 10) };
            bool ok = h.Tray.SaveSettings(Settings(20, notify: false));

            Assert.True(ok);
            Assert.Empty(h.Calls);
            Assert.Single(h.Manager.AppliedSettings);
        });
    }

    [Fact]
    public void SaveSettings_RaisingThreshold_NotifiesNewlyLowDevice()
    {
        WithHarness(h =>
        {
            h.Manager.Snapshot = new[] { Dev(IdA, "Sample Mouse", 30) };
            h.Tray.Apply(h.Manager.Snapshot);
            Assert.Empty(h.Calls);

            Assert.True(h.Tray.SaveSettings(Settings(40)));

            var call = Assert.Single(h.Calls);
            Assert.Equal(IdA, call.Key);
            Assert.Equal("Sample Mouse の残量が 30% です", call.Body);

            // 同じ状態での再 Apply では重複通知しない。
            h.Tray.Apply(h.Manager.Snapshot);
            Assert.Single(h.Calls);
        });
    }

    [Fact]
    public void Apply_RecoverThenLowAgain_NotifiesAgain()
    {
        WithHarness(h =>
        {
            h.Tray.Apply(new[] { Dev(IdA, "Sample Mouse", 10) });
            Assert.Single(h.Calls);

            h.Tray.Apply(new[] { Dev(IdA, "Sample Mouse", 80) });
            Assert.Single(h.Calls);

            h.Tray.Apply(new[] { Dev(IdA, "Sample Mouse", 15) });
            Assert.Equal(2, h.Calls.Count);
            Assert.Equal("Sample Mouse の残量が 15% です", h.Calls[1].Body);
        });
    }

    [Fact]
    public void GetIconKeysInDisplayOrder_FollowsStatesOrderAcrossAddRemove()
    {
        WithHarness(h =>
        {
            var a = Dev(IdA, "A", 80);
            var b = Dev(IdB, "B", 80);
            var c = Dev(IdC, "C", 80);

            var s1 = new[] { a, b };
            h.Tray.Apply(s1);
            Assert.Equal(new[] { IdA, IdB }, h.Tray.GetIconKeysInDisplayOrder(s1));

            var s2 = new[] { b };
            h.Tray.Apply(s2);
            Assert.Equal(new[] { IdB }, h.Tray.GetIconKeysInDisplayOrder(s2));

            var s3 = new[] { c, b };
            h.Tray.Apply(s3);
            Assert.Equal(new[] { IdC, IdB }, h.Tray.GetIconKeysInDisplayOrder(s3));

            var s4 = new[] { a, b, c };
            h.Tray.Apply(s4);
            Assert.Equal(new[] { IdA, IdB, IdC }, h.Tray.GetIconKeysInDisplayOrder(s4));
        });
    }

    [Fact]
    public void GetIconKeysInDisplayOrder_NoDevices_ReturnsPlaceholder()
    {
        WithHarness(h =>
        {
            h.Tray.Apply(Array.Empty<DeviceState>());
            Assert.Equal(new[] { "__app__" }, h.Tray.GetIconKeysInDisplayOrder(Array.Empty<DeviceState>()));
        });
    }

    [Fact]
    public void GetIconKeysInDisplayOrder_DuplicateDeviceId_FirstWins()
    {
        WithHarness(h =>
        {
            var s = new[] { Dev(IdB, "B", 80), Dev(IdA, "A", 80), Dev(IdB, "B2", 80) };
            h.Tray.Apply(s);
            Assert.Equal(new[] { IdB, IdA }, h.Tray.GetIconKeysInDisplayOrder(s));
        });
    }

    [Fact]
    public void GetIconKeysInDisplayOrder_RemainingIconsAfterStatesOrderedOrdinal()
    {
        WithHarness(h =>
        {
            h.Tray.Apply(new[] { Dev(IdC, "C", 80), Dev(IdA, "A", 80), Dev(IdB, "B", 80) });

            // 現在の states にあるものが先頭、残りは序数順。
            var keys = h.Tray.GetIconKeysInDisplayOrder(new[] { Dev(IdB, "B", 80) });
            Assert.Equal(new[] { IdB, IdA, IdC }, keys);
        });
    }

    [Fact]
    public void Fallback_DeviceWithoutIcon_GoesToFirstIconKey()
    {
        WithHarness(h =>
        {
            var withIcons = new[] { Dev(IdB, "B", 80), Dev(IdA, "A", 80) };
            h.Tray.Apply(withIcons);

            // IdC にはアイコンが無い。通知は iconKeys 先頭（IdB）に集約され、自分のアイコンがある IdA はそのキー。
            var toNotify = new[] { Dev(IdC, "Sample Earbuds", 10), Dev(IdA, "Sample Mouse", 5) };
            var keys = h.Tray.GetIconKeysInDisplayOrder(withIcons);
            var groups = TrayIconManager.GroupLowBatteryNotifications(toNotify, keys);

            Assert.Equal(2, groups.Count);
            Assert.Equal((IdB, "Sample Earbuds の残量が 10% です"), groups[0]);
            Assert.Equal((IdA, "Sample Mouse の残量が 5% です"), groups[1]);
        });
    }

    [Fact]
    public void Group_MultipleFallbackDevices_JoinedWithNewline()
    {
        var toNotify = new[] { Dev(IdC, "X", 10), Dev(IdB, "Y", 5) };
        var groups = TrayIconManager.GroupLowBatteryNotifications(toNotify, new[] { "__app__" });

        var g = Assert.Single(groups);
        Assert.Equal("__app__", g.Key);
        Assert.Equal("X の残量が 10% です\nY の残量が 5% です", g.Body);
    }

    [Fact]
    public void Group_NoIconKeys_ReturnsEmpty()
    {
        Assert.Empty(TrayIconManager.GroupLowBatteryNotifications(new[] { Dev(IdA, "A", 5) }, Array.Empty<string>()));
    }

    [Fact]
    public void TrayIconId_IsStableAcrossReconnectAndRestart()
    {
        uint expected = TrayIconIdentity.GetStableId(IdA, "__app__");
        WithHarness(h =>
        {
            h.Tray.Apply(new[] { Dev(IdA, "Sample Mouse", 50) });
            Assert.Equal(expected, h.Tray.GetTrayIconId(IdA));

            // 切断（アイコンが消えてアプリアイコンになる）→ 再接続しても同じ uID。
            h.Tray.Apply(Array.Empty<DeviceState>());
            Assert.Null(h.Tray.GetTrayIconId(IdA));
            Assert.Equal(TrayIconIdentity.PlaceholderId, h.Tray.GetTrayIconId("__app__"));

            h.Tray.Apply(new[] { Dev(IdA, "Sample Mouse", 50) });
            Assert.Equal(expected, h.Tray.GetTrayIconId(IdA));
        });

        // アプリの再起動（別の TrayIconManager）でも同じ uID。
        WithHarness(h =>
        {
            h.Tray.Apply(new[] { Dev(IdB, "Sample Earbuds", 80), Dev(IdA, "Sample Mouse", 50) });
            Assert.Equal(expected, h.Tray.GetTrayIconId(IdA));
            Assert.Equal(TrayIconIdentity.GetStableId(IdB, "__app__"), h.Tray.GetTrayIconId(IdB));
        });
    }
}
