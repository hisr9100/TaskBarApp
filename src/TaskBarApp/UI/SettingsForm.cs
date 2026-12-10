using System.Drawing;
using System.Globalization;
using TaskBarApp.Core;
using TaskBarApp.Diagnostics;
using TaskBarApp.Models;
using TaskBarApp.Settings;

namespace TaskBarApp.UI;

/// <summary>設定ウィンドウ（コードのみで構築）。OK で save を呼び、true なら閉じる。</summary>
internal sealed class SettingsForm : Form
{
    private const int ListWidth = 440;
    private const int ListHeight = 130;

    private readonly AppSettings _current;
    private readonly IReadOnlyList<DeviceState> _knownDevices;
    private readonly Func<AppSettings, bool> _save;

    // 開いた時点の端末選択（ダーティ判定用）。
    private readonly bool _initialShowAll;
    private readonly bool[] _initialChecked;
    private bool[]? _checksBeforeShowAll;

    public SettingsForm(AppSettings current, IReadOnlyList<DeviceState> knownDevices, Func<AppSettings, bool> save)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(knownDevices);
        ArgumentNullException.ThrowIfNull(save);

        _current = SettingsStore.Normalize(current);
        _knownDevices = knownDevices.Where(d => d is not null).ToList();
        _save = save;

        SuspendLayout();

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "TaskBarApp 設定";
        try
        {
            Icon = AppIcon.GetShared(32);
        }
        catch (Exception ex)
        {
            // アイコンが読めなくても設定ウィンドウは使えるようにする（既定のアイコンのまま）。
            AppLog.Warn("設定ウィンドウのアイコンの読み込みに失敗しました。", ex);
        }

        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        var root = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Dock = DockStyle.Fill,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        // 表示する端末
        var group = new GroupBox
        {
            Text = "残量を表示する端末",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Padding = new Padding(8),
            Margin = new Padding(0, 0, 0, 8),
        };

        var groupLayout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Dock = DockStyle.Fill,
        };
        groupLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        ShowAllRadio = new RadioButton
        {
            Text = "すべての端末を表示（新しく残量が取れた端末も自動で表示）",
            AutoSize = true,
            Margin = new Padding(3, 3, 3, 0),
        };
        SelectedOnlyRadio = new RadioButton
        {
            Text = "選択した端末だけ表示",
            AutoSize = true,
            Margin = new Padding(3, 3, 3, 3),
        };

        DeviceList = new CheckedListBox
        {
            CheckOnClick = true,
            IntegralHeight = false,
            Size = new Size(ListWidth, ListHeight),
            Margin = new Padding(20, 0, 3, 3),
            HorizontalScrollbar = true,
        };

        EmptyLabel = new Label
        {
            Text = "残量を取得できた端末がまだありません",
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(20, 0, 3, 3),
            Visible = _knownDevices.Count == 0,
        };

        IReadOnlyList<string> unmatched = TargetSelection.GetUnmatchedTargets(_current.TargetDevices, _knownDevices);
        UnmatchedLabel = new Label
        {
            Text = unmatched.Count > 0 ? "一覧にない指定（保持されます。チェックが0件のときは表示されません）: " + string.Join(", ", unmatched) : string.Empty,
            AutoSize = true,
            MaximumSize = new Size(ListWidth + 20, 0),
            Margin = new Padding(20, 0, 3, 3),
            Visible = unmatched.Count > 0,
        };

        var note = new Label
        {
            Text = "未接続の端末はトレイに表示されません",
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(3, 3, 3, 0),
        };

        groupLayout.Controls.Add(ShowAllRadio);
        groupLayout.Controls.Add(SelectedOnlyRadio);
        groupLayout.Controls.Add(DeviceList);
        groupLayout.Controls.Add(EmptyLabel);
        groupLayout.Controls.Add(UnmatchedLabel);
        groupLayout.Controls.Add(note);
        group.Controls.Add(groupLayout);

        // しきい値
        ThresholdInput = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 100,
            Width = 70,
            TextAlign = HorizontalAlignment.Right,
            Value = Math.Clamp(_current.LowBatteryThreshold, 0, 100),
            Anchor = AnchorStyles.Left,
        };

        // 更新間隔
        IntervalInput = new NumericUpDown
        {
            Minimum = AppSettings.MinRefreshIntervalSeconds,
            Maximum = SettingsStore.MaxRefreshIntervalSeconds,
            Width = 90,
            TextAlign = HorizontalAlignment.Right,
            Value = Math.Clamp(_current.RefreshIntervalSeconds, AppSettings.MinRefreshIntervalSeconds, SettingsStore.MaxRefreshIntervalSeconds),
            Anchor = AnchorStyles.Left,
        };

        var numbers = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 3,
            Margin = new Padding(0, 0, 0, 8),
        };
        numbers.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        numbers.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        numbers.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        numbers.Controls.Add(CreateRowLabel("低残量のしきい値:"), 0, 0);
        numbers.Controls.Add(ThresholdInput, 1, 0);
        numbers.Controls.Add(CreateRowLabel("% 以下で赤く表示・通知"), 2, 0);
        numbers.Controls.Add(CreateRowLabel("更新間隔:"), 0, 1);
        numbers.Controls.Add(IntervalInput, 1, 1);
        IntervalUnitLabel = CreateRowLabel("秒");
        numbers.Controls.Add(IntervalUnitLabel, 2, 1);

        // 低残量の通知
        NotifyLowBatteryCheck = new CheckBox
        {
            Text = "低残量を通知する",
            AutoSize = true,
            Checked = _current.NotifyLowBattery,
            Anchor = AnchorStyles.Left,
        };
        numbers.Controls.Add(NotifyLowBatteryCheck, 0, 2);
        numbers.SetColumnSpan(NotifyLowBatteryCheck, 3);

        // 自動起動
        StartWithWindowsCheck = new CheckBox
        {
            Text = "Windows の起動時に自動で起動する",
            AutoSize = true,
            Checked = _current.StartWithWindows,
            Margin = new Padding(3, 0, 3, 8),
        };

        // ボタン
        OkButton = new Button { Text = "OK", AutoSize = true, MinimumSize = new Size(80, 0) };
        CancelButtonControl = new Button { Text = "キャンセル", AutoSize = true, MinimumSize = new Size(80, 0) };
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            Dock = DockStyle.Fill,
            WrapContents = false,
            Margin = new Padding(0),
        };
        buttons.Controls.Add(CancelButtonControl);
        buttons.Controls.Add(OkButton);

        root.Controls.Add(group);
        root.Controls.Add(numbers);
        root.Controls.Add(StartWithWindowsCheck);
        root.Controls.Add(buttons);
        Controls.Add(root);

        AcceptButton = OkButton;
        CancelButton = CancelButtonControl;

        // 初期値
        bool showAll = TargetSelection.IsShowAll(_current);
        foreach (DeviceState device in _knownDevices)
        {
            DeviceList.Items.Add(new DeviceItem(device), showAll || TargetSelection.IsInitiallyChecked(device, _current));
        }

        ShowAllRadio.Checked = showAll;
        SelectedOnlyRadio.Checked = !showAll;
        UpdateListState();

        _initialShowAll = showAll;
        _initialChecked = GetCheckStates();

        ShowAllRadio.CheckedChanged += OnModeChanged;
        SelectedOnlyRadio.CheckedChanged += OnModeChanged;
        OkButton.Click += OnOkClick;
        CancelButtonControl.Click += OnCancelClick;

        ResumeLayout(false);
        PerformLayout();
    }

    internal RadioButton ShowAllRadio { get; }

    internal RadioButton SelectedOnlyRadio { get; }

    internal CheckedListBox DeviceList { get; }

    internal Label EmptyLabel { get; }

    internal Label UnmatchedLabel { get; }

    internal NumericUpDown ThresholdInput { get; }

    internal NumericUpDown IntervalInput { get; }

    internal CheckBox StartWithWindowsCheck { get; }
    internal Label IntervalUnitLabel { get; }

    internal CheckBox NotifyLowBatteryCheck { get; }

    internal Button OkButton { get; }

    internal Button CancelButtonControl { get; }

    /// <summary>一覧の表示文字列: "{Name}（{pct}%・{接続}）"。残量不明なら pct の代わりに「残量不明」。</summary>
    internal static string FormatDeviceItem(DeviceState d)
    {
        ArgumentNullException.ThrowIfNull(d);

        string battery = d.BatteryPercent is int pct
            ? pct.ToString(CultureInfo.InvariantCulture) + "%"
            : "残量不明";
        string connection = d.Connection switch
        {
            ConnectionState.Connected => "接続中",
            ConnectionState.Disconnected => "未接続",
            _ => "状態不明",
        };
        return $"{d.Name}（{battery}・{connection}）";
    }

    /// <summary>
    /// 開いた時点から端末の選択（表示モード、または選択モードでのチェック）が変わったか。最終状態どうしで比較する。
    /// 全表示モードでは一覧が見た目上すべてチェックされるため、チェックは比較しない。
    /// </summary>
    internal bool IsTargetSelectionChanged()
    {
        bool showAll = ShowAllRadio.Checked;
        if (showAll != _initialShowAll)
        {
            return true;
        }

        if (showAll)
        {
            return false;
        }

        return !GetCheckStates().SequenceEqual(_initialChecked);
    }

    /// <summary>
    /// 現在の UI 状態から保存用の新しい設定を作る。
    /// 端末の選択を変更していなければ TargetDevices / ShowNoDevices は開いた時点の値のまま（一覧にまだ出ていない指定を消さないため）。
    /// </summary>
    internal AppSettings BuildResult()
    {
        AppSettings result = SettingsStore.Normalize(_current);
        result.LowBatteryThreshold = (int)ThresholdInput.Value;
        result.RefreshIntervalSeconds = (int)IntervalInput.Value;
        result.StartWithWindows = StartWithWindowsCheck.Checked;
        result.NotifyLowBattery = NotifyLowBatteryCheck.Checked;

        if (!IsTargetSelectionChanged())
        {
            return result;
        }

        var checkedIds = new List<string>();
        foreach (object item in DeviceList.CheckedItems)
        {
            if (item is DeviceItem deviceItem)
            {
                checkedIds.Add(deviceItem.State.DeviceId);
            }
        }

        TargetSelectionResult selection = TargetSelection.Compute(_current.TargetDevices, _knownDevices, checkedIds, ShowAllRadio.Checked);
        result.TargetDevices = selection.TargetDevices;
        result.ShowNoDevices = selection.ShowNoDevices;
        return result;
    }

    private bool[] GetCheckStates()
    {
        var states = new bool[DeviceList.Items.Count];
        for (int i = 0; i < states.Length; i++)
        {
            states[i] = DeviceList.GetItemChecked(i);
        }

        return states;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // 共有アイコン（AppIcon.GetShared）を Form の後始末に巻き込まないよう外しておく。
            try
            {
                Icon = null;
            }
            catch (Exception ex)
            {
                AppLog.Warn("設定ウィンドウのアイコン解除に失敗しました。", ex);
            }
        }

        base.Dispose(disposing);
    }

    private static Label CreateRowLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
    };

    private void UpdateListState()
    {
        if (ShowAllRadio.Checked)
        {
            // 「選択した端末だけ」から切り替えるときは、戻したときに復元できるようチェック状態を覚えておく。
            if (DeviceList.Enabled)
            {
                _checksBeforeShowAll = Enumerable.Range(0, DeviceList.Items.Count)
                    .Select(DeviceList.GetItemChecked)
                    .ToArray();
            }

            for (int i = 0; i < DeviceList.Items.Count; i++)
            {
                DeviceList.SetItemChecked(i, true);
            }

            DeviceList.Enabled = false;
        }
        else
        {
            // 「すべて」に切り替える前のチェック状態があれば復元する（無ければ現在の状態を引き継ぐ）。
            if (_checksBeforeShowAll is { } saved && saved.Length == DeviceList.Items.Count)
            {
                for (int i = 0; i < saved.Length; i++)
                {
                    DeviceList.SetItemChecked(i, saved[i]);
                }
            }

            _checksBeforeShowAll = null;
            DeviceList.Enabled = true;
        }
    }

    private void OnModeChanged(object? sender, EventArgs e)
    {
        try
        {
            UpdateListState();
        }
        catch (Exception ex)
        {
            ReportError("設定ウィンドウの表示切り替えに失敗しました。", ex);
        }
    }

    private void OnOkClick(object? sender, EventArgs e)
    {
        try
        {
            if (_save(BuildResult()))
            {
                Close();
            }
        }
        catch (Exception ex)
        {
            ReportError("設定の保存処理でエラーが発生しました。", ex);
        }
    }

    private void OnCancelClick(object? sender, EventArgs e)
    {
        try
        {
            Close();
        }
        catch (Exception ex)
        {
            ReportError("設定ウィンドウを閉じる処理でエラーが発生しました。", ex);
        }
    }

    private void ReportError(string message, Exception ex)
    {
        AppLog.Error(message, ex);
        try
        {
            MessageBox.Show(this, $"{message}\n{ex.Message}", "TaskBarApp", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception inner)
        {
            AppLog.Error("エラーメッセージの表示に失敗しました。", inner);
        }
    }

    /// <summary>CheckedListBox の項目。</summary>
    internal sealed class DeviceItem
    {
        public DeviceItem(DeviceState state)
        {
            State = state;
        }

        public DeviceState State { get; }

        public override string ToString() => FormatDeviceItem(State);
    }
}
