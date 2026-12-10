using TaskBarApp.Core;
using TaskBarApp.Models;
using TaskBarApp.UI;

namespace TaskBarApp.Tests;

public class LowBatteryTrackerTests
{
    private const string IdA = "001122AABBCC";
    private const string IdB = "001122AABBCD";

    private static DeviceState Dev(string id, int? pct, ConnectionState c = ConnectionState.Connected, string name = "Sample")
        => new(id, name, pct, c, null, null);

    private static IReadOnlyList<DeviceState> U(LowBatteryTracker t, int threshold, bool enabled, params DeviceState[] list)
        => t.Update(list, threshold, enabled);

    [Fact]
    public void FirstLow_Notifies_SecondTime_DoesNot()
    {
        var t = new LowBatteryTracker();
        Assert.Single(U(t, 20, true, Dev(IdA, 15)));
        Assert.Empty(U(t, 20, true, Dev(IdA, 15)));
        Assert.Empty(U(t, 20, true, Dev(IdA, 10)));
    }

    [Fact]
    public void Threshold_Equal_Notifies_PlusOne_DoesNot()
    {
        var t = new LowBatteryTracker();
        Assert.Single(U(t, 20, true, Dev(IdA, 20)));
        var t2 = new LowBatteryTracker();
        Assert.Empty(U(t2, 20, true, Dev(IdA, 21)));
    }

    [Fact]
    public void RecoverThenDropAgain_NotifiesAgain()
    {
        var t = new LowBatteryTracker();
        Assert.Single(U(t, 20, true, Dev(IdA, 15)));
        Assert.Empty(U(t, 20, true, Dev(IdA, 21)));
        Assert.Single(U(t, 20, true, Dev(IdA, 19)));
    }

    [Fact]
    public void NullBatteryInBetween_StillLow_DoesNotRenotify()
    {
        var t = new LowBatteryTracker();
        Assert.Single(U(t, 20, true, Dev(IdA, 15)));
        Assert.Empty(U(t, 20, true, Dev(IdA, null)));
        Assert.Empty(U(t, 20, true, Dev(IdA, 15)));
    }

    [Fact]
    public void DisappearAndReappearLow_DoesNotRenotify()
    {
        var t = new LowBatteryTracker();
        Assert.Single(U(t, 20, true, Dev(IdA, 15)));
        Assert.Empty(U(t, 20, true));
        Assert.Empty(U(t, 20, true, Dev(IdA, 15)));
    }

    [Fact]
    public void RecoverWhileAbsent_ReappearThenDrop_Renotifies()
    {
        var t = new LowBatteryTracker();
        Assert.Single(U(t, 20, true, Dev(IdA, 15)));
        Assert.Empty(U(t, 20, true));
        Assert.Empty(U(t, 20, true, Dev(IdA, 80)));
        Assert.Single(U(t, 20, true, Dev(IdA, 10)));
    }

    [Fact]
    public void Disconnected_Ignored()
    {
        var t = new LowBatteryTracker();
        Assert.Empty(U(t, 20, true, Dev(IdA, 5, ConnectionState.Disconnected)));
        // 記録もされていないので、接続後に通知される
        Assert.Single(U(t, 20, true, Dev(IdA, 5)));
    }

    [Fact]
    public void Disconnected_DoesNotClearRecord()
    {
        var t = new LowBatteryTracker();
        Assert.Single(U(t, 20, true, Dev(IdA, 5)));
        Assert.Empty(U(t, 20, true, Dev(IdA, 90, ConnectionState.Disconnected)));
        Assert.Empty(U(t, 20, true, Dev(IdA, 5)));
    }

    [Fact]
    public void Unknown_IsTarget()
    {
        var t = new LowBatteryTracker();
        Assert.Single(U(t, 20, true, Dev(IdA, 5, ConnectionState.Unknown)));
    }

    [Fact]
    public void RaisingThreshold_NotifiesNewly()
    {
        var t = new LowBatteryTracker();
        Assert.Empty(U(t, 20, true, Dev(IdA, 30)));
        Assert.Single(U(t, 40, true, Dev(IdA, 30)));
    }

    [Fact]
    public void LoweringThreshold_ClearsRecord_ThenDropNotifies()
    {
        var t = new LowBatteryTracker();
        Assert.Single(U(t, 40, true, Dev(IdA, 30)));
        Assert.Empty(U(t, 20, true, Dev(IdA, 30)));
        Assert.Single(U(t, 20, true, Dev(IdA, 18)));
    }

    [Fact]
    public void Disabled_ReturnsEmpty_ThenEnabledNotifiesLow()
    {
        var t = new LowBatteryTracker();
        Assert.Empty(U(t, 20, false, Dev(IdA, 5)));
        Assert.Single(U(t, 20, true, Dev(IdA, 5)));
    }

    [Fact]
    public void NotifiedWhileOn_OffThenOn_StillLow_DoesNotRenotify()
    {
        var t = new LowBatteryTracker();
        Assert.Single(U(t, 20, true, Dev(IdA, 5)));
        Assert.Empty(U(t, 20, false, Dev(IdA, 5)));
        Assert.Empty(U(t, 20, true, Dev(IdA, 5)));
    }

    [Fact]
    public void Disabled_RecoveryStillClearsRecord()
    {
        var t = new LowBatteryTracker();
        Assert.Single(U(t, 20, true, Dev(IdA, 5)));
        Assert.Empty(U(t, 20, false, Dev(IdA, 90)));
        Assert.Single(U(t, 20, true, Dev(IdA, 5)));
    }

    [Fact]
    public void MultipleLow_ReturnedInInputOrder()
    {
        var t = new LowBatteryTracker();
        var r = U(t, 20, true, Dev(IdB, 10), Dev(IdA, 5));
        Assert.Equal(new[] { IdB, IdA }, r.Select(d => d.DeviceId).ToArray());
        Assert.Empty(U(t, 20, true, Dev(IdB, 10), Dev(IdA, 5)));
    }

    [Fact]
    public void DeviceId_CaseInsensitive()
    {
        var t = new LowBatteryTracker();
        Assert.Single(U(t, 20, true, Dev("001122aabbcc", 5)));
        Assert.Empty(U(t, 20, true, Dev("001122AABBCC", 5)));
    }

    [Fact]
    public void FormatMessage_UsesName()
    {
        Assert.Equal("OpenRun Pro 2 by Shokz の残量が 18% です",
            LowBatteryTracker.FormatMessage(Dev(IdA, 18, name: "OpenRun Pro 2 by Shokz")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void FormatMessage_BlankName_UsesDeviceId(string name)
    {
        Assert.Equal($"{IdA} の残量が 7% です", LowBatteryTracker.FormatMessage(Dev(IdA, 7, name: name)));
    }

    [Fact]
    public void Title_IsExpected()
    {
        Assert.Equal("バッテリー残量が少なくなっています", LowBatteryTracker.Title);
    }

    // ---- TrayIconManager.GroupLowBatteryNotifications ----

    [Fact]
    public void Group_OwnKeyPreferred()
    {
        var r = TrayIconManager.GroupLowBatteryNotifications(
            new[] { Dev(IdB, 5, name: "B") }, new[] { IdA, IdB });
        var g = Assert.Single(r);
        Assert.Equal(IdB, g.Key);
        Assert.Equal(LowBatteryTracker.FormatMessage(Dev(IdB, 5, name: "B")), g.Body);
    }

    [Fact]
    public void Group_NoOwnKey_FallsBackToFirstKey()
    {
        var r = TrayIconManager.GroupLowBatteryNotifications(
            new[] { Dev(IdB, 5, name: "B") }, new[] { IdA, "001122AABBCE" });
        Assert.Equal(IdA, Assert.Single(r).Key);
    }

    [Fact]
    public void Group_SameKey_JoinedWithNewline_InFirstAppearanceOrder()
    {
        var a = Dev(IdA, 5, name: "A");
        var b = Dev(IdB, 6, name: "B");
        var c = Dev("001122AABBCE", 7, name: "C");
        // 自身のキーが無い b, c は先頭キー(IdA)に集約され、a と同じ通知にまとまる
        var r = TrayIconManager.GroupLowBatteryNotifications(new[] { b, a, c }, new[] { IdA });
        var g = Assert.Single(r);
        Assert.Equal(IdA, g.Key);
        Assert.Equal(
            LowBatteryTracker.FormatMessage(b) + "\n" + LowBatteryTracker.FormatMessage(a) + "\n" + LowBatteryTracker.FormatMessage(c),
            g.Body);
    }

    [Fact]
    public void Group_DifferentKeys_StayedSeparate()
    {
        var a = Dev(IdA, 5, name: "A");
        var b = Dev(IdB, 6, name: "B");
        var r = TrayIconManager.GroupLowBatteryNotifications(new[] { b, a }, new[] { IdA, IdB });
        Assert.Equal(new[] { IdB, IdA }, r.Select(x => x.Key).ToArray());
    }

    [Fact]
    public void Group_EmptyKeys_ReturnsEmpty()
    {
        var r = TrayIconManager.GroupLowBatteryNotifications(new[] { Dev(IdA, 5) }, Array.Empty<string>());
        Assert.Empty(r);
    }
}
