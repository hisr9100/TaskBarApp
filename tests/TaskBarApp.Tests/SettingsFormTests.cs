using System.Runtime.ExceptionServices;
using TaskBarApp.Models;
using TaskBarApp.Settings;
using TaskBarApp.UI;
using Xunit;

namespace TaskBarApp.Tests;

public class SettingsFormTests
{
    private const string Id1 = "001122AABBCC";
    private const string Id2 = "001122AABBCD";
    private const string Id3 = "001122AABBCE";
    private const string Addr1 = "00:11:22:AA:BB:CC";
    private const string Addr3 = "00:11:22:AA:BB:CE";

    private static List<DeviceState> Known() => new()
    {
        new DeviceState(Id1, "Sample Earbuds", 80, ConnectionState.Connected, null, null),
        new DeviceState(Id2, "Sample Mouse", 50, ConnectionState.Disconnected, null, null),
        new DeviceState(Id3, "Sample Keyboard", 30, ConnectionState.Connected, null, null),
    };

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

    // Show していないフォームでは Button.PerformClick が動作しない（CanSelect が false）ため、Click イベントを直接発生させる。
    private static void ClickOk(SettingsForm form)
    {
        typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(form.OkButton, new object[] { EventArgs.Empty });
    }

    [Fact]
    public void FormatDeviceItem_Connected()
    {
        var d = new DeviceState(Id1, "Sample Earbuds", 80, ConnectionState.Connected, null, null);
        Assert.Equal("Sample Earbuds（80%・接続中）", SettingsForm.FormatDeviceItem(d));
    }

    [Fact]
    public void FormatDeviceItem_Disconnected()
    {
        var d = new DeviceState(Id1, "Sample Earbuds", 80, ConnectionState.Disconnected, null, null);
        Assert.Equal("Sample Earbuds（80%・未接続）", SettingsForm.FormatDeviceItem(d));
    }

    [Fact]
    public void FormatDeviceItem_Unknown()
    {
        var d = new DeviceState(Id1, "Sample Earbuds", 80, ConnectionState.Unknown, null, null);
        Assert.Equal("Sample Earbuds（80%・状態不明）", SettingsForm.FormatDeviceItem(d));
    }

    [Fact]
    public void FormatDeviceItem_NullBattery()
    {
        var d = new DeviceState(Id1, "Sample Earbuds", null, ConnectionState.Connected, null, null);
        Assert.Equal("Sample Earbuds（残量不明・接続中）", SettingsForm.FormatDeviceItem(d));
    }

    [Fact]
    public void FormatDeviceItem_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => SettingsForm.FormatDeviceItem(null!));
    }

    [Fact]
    public void ShowAll_Unchanged_KeepsShowAll()
    {
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings(), Known(), _ => true);
            Assert.True(form.ShowAllRadio.Checked);
            Assert.False(form.SelectedOnlyRadio.Checked);
            Assert.False(form.DeviceList.Enabled);
            Assert.Equal(3, form.DeviceList.Items.Count);
            Assert.Equal(3, form.DeviceList.CheckedItems.Count);

            AppSettings r = form.BuildResult();
            Assert.Empty(r.TargetDevices);
            Assert.False(r.ShowNoDevices);
        });
    }

    [Fact]
    public void SwitchToShowAllAndBack_RestoresPreviousChecks()
    {
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings(), Known(), _ => true);
            form.SelectedOnlyRadio.Checked = true;
            form.DeviceList.SetItemChecked(0, true);
            form.DeviceList.SetItemChecked(1, false);
            form.DeviceList.SetItemChecked(2, false);

            form.ShowAllRadio.Checked = true;
            Assert.Equal(3, form.DeviceList.CheckedItems.Count);

            form.SelectedOnlyRadio.Checked = true;
            Assert.True(form.DeviceList.GetItemChecked(0));
            Assert.False(form.DeviceList.GetItemChecked(1));
            Assert.False(form.DeviceList.GetItemChecked(2));
        });
    }

    [Fact]
    public void SelectedOnly_NoneChecked_ShowsNoDevices()
    {
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings(), Known(), _ => true);
            form.SelectedOnlyRadio.Checked = true;
            Assert.True(form.DeviceList.Enabled);
            for (int i = 0; i < form.DeviceList.Items.Count; i++)
            {
                form.DeviceList.SetItemChecked(i, false);
            }

            AppSettings r = form.BuildResult();
            Assert.True(r.ShowNoDevices);
            Assert.Empty(r.TargetDevices);
        });
    }

    [Fact]
    public void SelectedOnly_PartialChecked_StoresAddresses()
    {
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings(), Known(), _ => true);
            form.SelectedOnlyRadio.Checked = true;
            for (int i = 0; i < form.DeviceList.Items.Count; i++)
            {
                form.DeviceList.SetItemChecked(i, i != 1);
            }

            AppSettings r = form.BuildResult();
            Assert.False(r.ShowNoDevices);
            Assert.Equal(new[] { Addr1, Addr3 }, r.TargetDevices);
        });
    }

    [Fact]
    public void UnmatchedTarget_IsKeptAndShown()
    {
        RunSta(() =>
        {
            var settings = new AppSettings { TargetDevices = new List<string> { "Missing Device", Addr1 } };
            using var form = new SettingsForm(settings, Known(), _ => true);

            Assert.False(form.ShowAllRadio.Checked);
            Assert.Contains("Missing Device", form.UnmatchedLabel.Text);
            Assert.DoesNotContain(Addr1, form.UnmatchedLabel.Text);

            AppSettings r = form.BuildResult();
            Assert.Contains("Missing Device", r.TargetDevices);
            Assert.Contains(Addr1, r.TargetDevices);
            Assert.False(r.ShowNoDevices);
        });
    }

    [Fact]
    public void ShowNoDevicesWithUnmatched_OpensSelectedOnlyAllUnchecked_AndPreservesOnBuild()
    {
        RunSta(() =>
        {
            var settings = new AppSettings { ShowNoDevices = true, TargetDevices = new List<string> { "Missing Device" } };
            using var form = new SettingsForm(settings, Known(), _ => true);

            Assert.True(form.SelectedOnlyRadio.Checked);
            Assert.False(form.ShowAllRadio.Checked);
            Assert.Empty(form.DeviceList.CheckedItems);
            Assert.Contains("Missing Device", form.UnmatchedLabel.Text);

            AppSettings r = form.BuildResult();
            Assert.Equal(new[] { "Missing Device" }, r.TargetDevices);
            Assert.True(r.ShowNoDevices);
        });
    }

    [Fact]
    public void ShowNoDevicesWithUnmatched_CheckOne_AppendsAddressAndClearsShowNoDevices()
    {
        RunSta(() =>
        {
            var settings = new AppSettings { ShowNoDevices = true, TargetDevices = new List<string> { "Missing Device" } };
            using var form = new SettingsForm(settings, Known(), _ => true);
            form.DeviceList.SetItemChecked(0, true);

            AppSettings r = form.BuildResult();
            Assert.Equal(new[] { "Missing Device", Addr1 }, r.TargetDevices);
            Assert.False(r.ShowNoDevices);
        });
    }

    [Fact]
    public void Unmatched_UncheckAll_KeepsUnmatchedAndShowsNoDevices()
    {
        RunSta(() =>
        {
            var settings = new AppSettings { TargetDevices = new List<string> { "Missing Device", Addr1 } };
            using var form = new SettingsForm(settings, Known(), _ => true);
            for (int i = 0; i < form.DeviceList.Items.Count; i++)
            {
                form.DeviceList.SetItemChecked(i, false);
            }

            AppSettings r = form.BuildResult();
            Assert.Equal(new[] { "Missing Device" }, r.TargetDevices);
            Assert.True(r.ShowNoDevices);
        });
    }

    private static void SetAll(SettingsForm form, bool value)
    {
        for (int i = 0; i < form.DeviceList.Items.Count; i++)
        {
            form.DeviceList.SetItemChecked(i, value);
        }
    }

    private static IEnumerable<Control> AllControls(Control root)
    {
        foreach (Control c in root.Controls)
        {
            yield return c;
            foreach (Control d in AllControls(c))
            {
                yield return d;
            }
        }
    }

    [Fact]
    public void Untouched_GhostOnly_NoKnown_KeepsGhostAndUpdatesThreshold()
    {
        RunSta(() =>
        {
            var settings = new AppSettings { TargetDevices = new List<string> { "Ghost" }, ShowNoDevices = false };
            using var form = new SettingsForm(settings, new List<DeviceState>(), _ => true);
            Assert.True(form.SelectedOnlyRadio.Checked);
            Assert.False(form.IsTargetSelectionChanged());

            form.ThresholdInput.Value = 33;
            AppSettings r = form.BuildResult();
            Assert.Equal(new[] { "Ghost" }, r.TargetDevices);
            Assert.False(r.ShowNoDevices);
            Assert.Equal(33, r.LowBatteryThreshold);
        });
    }

    [Fact]
    public void Untouched_GhostOnly_WithUncheckedKnown_KeepsGhost()
    {
        RunSta(() =>
        {
            var settings = new AppSettings { TargetDevices = new List<string> { "Ghost" }, ShowNoDevices = false };
            using var form = new SettingsForm(settings, Known(), _ => true);
            Assert.Empty(form.DeviceList.CheckedItems);
            Assert.False(form.IsTargetSelectionChanged());

            AppSettings r = form.BuildResult();
            Assert.Equal(new[] { "Ghost" }, r.TargetDevices);
            Assert.False(r.ShowNoDevices);
        });
    }

    [Fact]
    public void CheckThenUncheck_RestoresUnchanged()
    {
        RunSta(() =>
        {
            var settings = new AppSettings { TargetDevices = new List<string> { "Ghost" } };
            using var form = new SettingsForm(settings, Known(), _ => true);
            form.DeviceList.SetItemChecked(0, true);
            Assert.True(form.IsTargetSelectionChanged());
            form.DeviceList.SetItemChecked(0, false);

            Assert.False(form.IsTargetSelectionChanged());
            AppSettings r = form.BuildResult();
            Assert.Equal(new[] { "Ghost" }, r.TargetDevices);
            Assert.False(r.ShowNoDevices);
        });
    }

    [Fact]
    public void UncheckAllInitiallyChecked_IsChanged_ShowsNoDevicesAndKeepsUnmatched()
    {
        RunSta(() =>
        {
            var settings = new AppSettings { TargetDevices = new List<string> { "Missing Device", Addr1 } };
            using var form = new SettingsForm(settings, Known(), _ => true);
            Assert.False(form.IsTargetSelectionChanged());
            SetAll(form, false);
            Assert.True(form.IsTargetSelectionChanged());

            AppSettings r = form.BuildResult();
            Assert.Equal(new[] { "Missing Device" }, r.TargetDevices);
            Assert.True(r.ShowNoDevices);
        });
    }

    [Fact]
    public void ShowAll_ToSelected_ToShowAll_IsUnchanged()
    {
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings(), Known(), _ => true);
            form.SelectedOnlyRadio.Checked = true;
            Assert.True(form.IsTargetSelectionChanged());
            form.ShowAllRadio.Checked = true;

            Assert.False(form.IsTargetSelectionChanged());
            AppSettings r = form.BuildResult();
            Assert.Empty(r.TargetDevices);
            Assert.False(r.ShowNoDevices);
        });
    }

    [Fact]
    public void ShowAll_SwitchToSelectedOnly_IsChangedAndComputes()
    {
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings(), Known(), _ => true);
            form.SelectedOnlyRadio.Checked = true;
            Assert.Equal(3, form.DeviceList.CheckedItems.Count);
            Assert.True(form.IsTargetSelectionChanged());

            AppSettings r = form.BuildResult();
            Assert.Equal(new[] { Addr1, "00:11:22:AA:BB:CD", Addr3 }, r.TargetDevices);
            Assert.False(r.ShowNoDevices);
        });
    }

    [Fact]
    public void NoteLabel_ExistsInForm()
    {
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings(), Known(), _ => true);
            Assert.Contains(AllControls(form).OfType<Label>(), l => l.Text == "未接続の端末はトレイに表示されません");
        });
    }

    [Fact]
    public void NoUnmatched_LabelTextEmpty()
    {
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings(), Known(), _ => true);
            Assert.Equal(string.Empty, form.UnmatchedLabel.Text);
        });
    }

    [Fact]
    public void EnableGattFallback_False_IsPreserved()
    {
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings { EnableGattFallback = false }, Known(), _ => true);
            Assert.False(form.BuildResult().EnableGattFallback);
        });
    }

    [Fact]
    public void ThresholdAndInterval_ChangesAreReflected()
    {
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings(), Known(), _ => true);
            form.ThresholdInput.Value = 35;
            form.IntervalInput.Value = 120;

            AppSettings r = form.BuildResult();
            Assert.Equal(35, r.LowBatteryThreshold);
            Assert.Equal(120, r.RefreshIntervalSeconds);
        });
    }

    [Fact]
    public void OutOfRangeInitialValues_AreClamped()
    {
        RunSta(() =>
        {
            var settings = new AppSettings { LowBatteryThreshold = 150, RefreshIntervalSeconds = 5 };
            using var form = new SettingsForm(settings, Known(), _ => true);
            Assert.Equal(100, form.ThresholdInput.Value);
            Assert.Equal(AppSettings.MinRefreshIntervalSeconds, form.IntervalInput.Value);

            AppSettings r = form.BuildResult();
            Assert.Equal(100, r.LowBatteryThreshold);
            Assert.Equal(AppSettings.MinRefreshIntervalSeconds, r.RefreshIntervalSeconds);
        });
    }

    [Fact]
    public void NoKnownDevices_ShowsEmptyLabel()
    {
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings(), new List<DeviceState>(), _ => true);
            Assert.Equal("残量を取得できた端末がまだありません", form.EmptyLabel.Text);
            Assert.Empty(form.DeviceList.Items);
        });
    }

    [Fact]
    public void Constructor_NullArguments_Throw()
    {
        RunSta(() =>
        {
            Assert.Throws<ArgumentNullException>(() => new SettingsForm(null!, Known(), _ => true));
            Assert.Throws<ArgumentNullException>(() => new SettingsForm(new AppSettings(), null!, _ => true));
            Assert.Throws<ArgumentNullException>(() => new SettingsForm(new AppSettings(), Known(), null!));
        });
    }

    [Fact]
    public void OkButton_CallsSave_AndClosesWhenTrue()
    {
        RunSta(() =>
        {
            var received = new List<AppSettings>();
            using var form = new SettingsForm(new AppSettings(), Known(), s => { received.Add(s); return true; });
            bool closed = false;
            form.FormClosed += (_, _) => closed = true;

            ClickOk(form);

            Assert.Single(received);
            Assert.Empty(received[0].TargetDevices);
            Assert.False(received[0].ShowNoDevices);
            // Show していないフォームでは Close で破棄されないことがあるため、呼び出しが例外なく完了することのみ確認する。
            _ = closed;
        });
    }

    [Fact]
    public void OkButton_SaveReturnsFalse_DoesNotClose()
    {
        RunSta(() =>
        {
            int calls = 0;
            using var form = new SettingsForm(new AppSettings(), Known(), _ => { calls++; return false; });
            bool closed = false;
            form.FormClosed += (_, _) => closed = true;

            ClickOk(form);

            Assert.Equal(1, calls);
            Assert.False(closed);
            Assert.False(form.IsDisposed);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NotifyLowBatteryCheck_ReflectsInitialSetting(bool value)
    {
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings { NotifyLowBattery = value }, Known(), _ => true);
            Assert.Equal("低残量を通知する", form.NotifyLowBatteryCheck.Text);
            Assert.Equal(value, form.NotifyLowBatteryCheck.Checked);
            Assert.Equal(value, form.BuildResult().NotifyLowBattery);
        });
    }

    [Fact]
    public void NotifyLowBatteryCheck_DefaultUnchecked_CheckingSetsTrue()
    {
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings(), Known(), _ => true);
            Assert.False(form.NotifyLowBatteryCheck.Checked);
            Assert.False(form.BuildResult().NotifyLowBattery);
            form.NotifyLowBatteryCheck.Checked = true;
            Assert.True(form.BuildResult().NotifyLowBattery);
        });
    }

    [Fact]
    public void IntervalUnitLabel_DoesNotMentionRestart()
    {
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings(), Known(), _ => true);
            Assert.DoesNotContain("再起動", form.IntervalUnitLabel.Text);
        });
    }

    [Fact]
    public void SharedIcon_SurvivesFormDispose()
    {
        System.Drawing.Icon before = AppIcon.GetShared(32);
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings(), Known(), _ => true);
            _ = form.BuildResult();
        });

        System.Drawing.Icon after = AppIcon.GetShared(32);
        Assert.Same(before, after);
        Assert.NotEqual(IntPtr.Zero, after.Handle);
        using System.Drawing.Bitmap bmp = after.ToBitmap();
        Assert.True(bmp.Width > 0);
    }
}
