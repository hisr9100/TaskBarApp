using System.Drawing;
using TaskBarApp.Core;
using TaskBarApp.Diagnostics;
using TaskBarApp.Models;
using TaskBarApp.Settings;

namespace TaskBarApp.UI;

/// <summary>デバイスごとの通知領域アイコンを管理する。UI スレッド専用（StatesChanged は任意スレッドから受ける）。</summary>
public sealed class TrayIconManager : IDisposable
{
    private const string PlaceholderId = "__app__";

    private readonly IDeviceStateManager _manager;
    private readonly SettingsStore _store;
    private readonly SynchronizationContext _ui;
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly ContextMenuStrip _menu;
    private readonly LowBatteryTracker _lowBattery = new();

    private AppSettings _settings;
    private SettingsForm? _settingsForm;
    private volatile bool _disposed;
    private bool _shown;
    private readonly Func<bool, Exception?> _autoStartSync;

    /// <param name="autoStartSync">
    /// 設定保存後に自動起動の登録をそろえる処理（引数: 有効か。戻り値: 失敗時の例外、成功なら null）。
    /// 省略時は何もしない（テストで実レジストリに触れないため）。常駐時は TrayApplicationContext が実処理を渡す。
    /// </param>
    public TrayIconManager(IDeviceStateManager manager, AppSettings settings, SettingsStore store, SynchronizationContext uiContext, Func<bool, Exception?>? autoStartSync = null)
    {
        _autoStartSync = autoStartSync ?? (_ => null);
        _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _ui = uiContext ?? throw new ArgumentNullException(nameof(uiContext));
        _menu = BuildMenu();
        LowBatteryNotificationSink = ShowLowBatteryBalloon;
    }

    /// <summary>低残量通知の実発行（通知元アイコンのキー, タイトル, 本文）。既定はそのアイコンの ShowBalloonTip。テストで差し替える。</summary>
    internal Action<string, string, string> LowBatteryNotificationSink { get; set; }

    /// <summary>「終了」が選ばれた。UI スレッドで発火。</summary>
    public event EventHandler? ExitRequested;

    /// <summary>UI スレッドで呼ぶ。現在のスナップショットでアイコンを作成し、StatesChanged の購読を開始する。</summary>
    public void Show()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_shown)
        {
            return;
        }

        _shown = true;

        Apply(SafeGetSnapshot());
        _manager.StatesChanged += OnStatesChanged;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _manager.StatesChanged -= OnStatesChanged;

        SettingsForm? form = _settingsForm;
        _settingsForm = null;
        if (form is not null)
        {
            try
            {
                if (!form.IsDisposed)
                {
                    form.Close();
                }

                form.Dispose();
            }
            catch (Exception ex)
            {
                AppLog.Warn("設定ウィンドウの破棄に失敗しました。", ex);
            }
        }

        foreach (Entry entry in _entries.Values)
        {
            DisposeEntry(entry);
        }

        _entries.Clear();
        _menu.Dispose();
    }

    private ContextMenuStrip BuildMenu() =>
        CreateMenu(OpenSettings, () => ExitRequested?.Invoke(this, EventArgs.Empty));

    /// <summary>右クリックメニュー: タイトル（グレーアウト）／設定／終了。</summary>
    internal static ContextMenuStrip CreateMenu(Action openSettings, Action exit)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem($"TaskBarApp v{AppVersion.Display}") { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("設定", null, (_, _) => openSettings());
        menu.Items.Add("終了", null, (_, _) => exit());
        return menu;
    }

    /// <summary>アイコンの左クリックで設定ウィンドウを開く（右クリックは従来どおりメニュー）。</summary>
    internal static bool ShouldOpenSettingsOnClick(MouseButtons button) => button == MouseButtons.Left;

    private void OnIconMouseClick(object? sender, MouseEventArgs e)
    {
        if (_disposed || !ShouldOpenSettingsOnClick(e.Button))
        {
            return;
        }

        OpenSettings();
    }

    private void OpenSettings()
    {
        try
        {
            if (_disposed)
            {
                return;
            }

            SettingsForm? existing = _settingsForm;
            if (existing is not null && !existing.IsDisposed)
            {
                if (existing.WindowState == FormWindowState.Minimized)
                {
                    existing.WindowState = FormWindowState.Normal;
                }

                existing.Show();
                existing.Activate();
                existing.BringToFront();
                return;
            }

            var form = new SettingsForm(_settings, _manager.GetKnownDevices(), SaveSettings);
            form.FormClosed += (_, _) =>
            {
                if (ReferenceEquals(_settingsForm, form))
                {
                    _settingsForm = null;
                }
            };
            _settingsForm = form;
            form.Show();
            form.Activate();
        }
        catch (Exception ex)
        {
            AppLog.Error("設定ウィンドウを開けませんでした。", ex);
            ShowError($"設定ウィンドウを開けませんでした。\n{ex.Message}");
        }
    }

    /// <summary>設定ウィンドウの OK から呼ばれる。保存に成功したら即時反映して true。</summary>
    internal bool SaveSettings(AppSettings next)
    {
        try
        {
            _store.Save(next);
        }
        catch (Exception ex)
        {
            AppLog.Error($"設定の保存に失敗しました: {_store.FilePath}", ex);
            ShowError($"設定の保存に失敗しました。\n{ex.Message}");
            return false;
        }

        // 保存済みの内容を先に手元の設定にしておく（反映で失敗しても、次に開く設定ウィンドウはファイルと一致する）。
        _settings = SettingsStore.Normalize(next);

        // 自動起動の登録/解除。失敗しても設定は保存済みなので閉じてよい（次回起動時にも設定に合わせて登録し直す）。
        if (_autoStartSync(_settings.StartWithWindows) is Exception autoStartError)
        {
            ShowError($"設定は保存しましたが、自動起動の{(_settings.StartWithWindows ? "登録" : "解除")}に失敗しました。\n{autoStartError.Message}");
        }

        try
        {
            // ApplySettings は同期的に StatesChanged を発火し、OnStatesChanged が ApplyLatest を Post する。
            // 下の Apply と二重になるが、どちらもその時点の最新スナップショットを描くので同じ結果に収束する。
            _manager.ApplySettings(next);
            Apply(SafeGetSnapshot());
        }
        catch (Exception ex)
        {
            AppLog.Error("保存した設定の反映に失敗しました。", ex);
            ShowError($"設定は保存しましたが、表示への反映に失敗しました。アプリを再起動してください。\n{ex.Message}");
        }

        return true;
    }

    private static void ShowError(string message)
    {
        try
        {
            MessageBox.Show(message, "TaskBarApp", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            AppLog.Error("エラーメッセージの表示に失敗しました。", ex);
        }
    }

    private void OnStatesChanged(object? sender, DeviceStatesChangedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        // e.States は使わない。バックグラウンドの通知と ApplySettings の順序が入れ替わると
        // 古い設定で絞ったスナップショットで上書きしてしまうため、UI スレッドで実行する時点の最新を描く。
        _ui.Post(_ => ApplyLatest(), null);
    }

    /// <summary>UI スレッドでのみ呼ぶ。その時点の最新スナップショットで更新する。Dispose 後は何もしない。</summary>
    private void ApplyLatest()
    {
        if (_disposed)
        {
            return;
        }

        Apply(SafeGetSnapshot());
    }

    /// <summary>GetSnapshot の例外はログに記録して空として扱う。</summary>
    private IReadOnlyList<DeviceState> SafeGetSnapshot()
    {
        try
        {
            return _manager.GetSnapshot() ?? Array.Empty<DeviceState>();
        }
        catch (Exception ex)
        {
            AppLog.Error("スナップショットの取得に失敗しました。", ex);
            return Array.Empty<DeviceState>();
        }
    }

    /// <summary>テスト用: キーのアイコンに付いている uID（アイコンが無ければ null）。</summary>
    internal uint? GetTrayIconId(string key) =>
        _entries.TryGetValue(key, out Entry? entry) ? TrayIconIdentity.GetId(entry.NotifyIcon) : null;

    /// <summary>UI スレッドでのみ呼ぶ。</summary>
    internal void Apply(IReadOnlyList<DeviceState> states)
    {
        if (_disposed)
        {
            return;
        }

        states ??= Array.Empty<DeviceState>();

        try
        {
            ApplyCore(states);
        }
        catch (Exception ex)
        {
            AppLog.Error("トレイアイコンの更新に失敗しました。", ex);
        }

        try
        {
            NotifyLowBattery(states);
        }
        catch (Exception ex)
        {
            AppLog.Error("低残量の通知処理に失敗しました。", ex);
        }
    }

    /// <summary>UI スレッドでのみ呼ぶ（アイコン更新の後）。新たに低残量になった端末をバルーン（Win10/11 ではトースト）で通知する。</summary>
    private void NotifyLowBattery(IReadOnlyList<DeviceState> states)
    {
        IReadOnlyList<DeviceState> toNotify = _lowBattery.Update(states, _settings.LowBatteryThreshold, _settings.NotifyLowBattery);
        if (toNotify.Count == 0)
        {
            return;
        }

        IReadOnlyList<(string Key, string Body)> groups = GroupLowBatteryNotifications(toNotify, GetIconKeysInDisplayOrder(states));
        if (groups.Count == 0)
        {
            AppLog.Warn($"通知に使えるトレイアイコンが無いため、低残量の通知を表示できませんでした（{toNotify.Count} 件）。");
            return;
        }

        foreach ((string key, string body) in groups)
        {
            try
            {
                LowBatteryNotificationSink(key, LowBatteryTracker.Title, body);
            }
            catch (Exception ex)
            {
                AppLog.Warn("低残量の通知の表示に失敗しました。", ex);
            }
        }
    }

    private void ShowLowBatteryBalloon(string key, string title, string body) =>
        _entries[key].NotifyIcon.ShowBalloonTip(10000, title, body, ToolTipIcon.Warning);

    /// <summary>
    /// 現在あるアイコンのキーを決定的な順で返す: 表示対象の端末（states の順、DeviceId 重複は先勝ち）のうちアイコンがあるもの、
    /// その後に placeholder（あれば）、最後にそれ以外の残存アイコン（序数順）。Dictionary の列挙順は削除・追加を挟むと表示順と一致しないため使わない。
    /// </summary>
    internal IReadOnlyList<string> GetIconKeysInDisplayOrder(IReadOnlyList<DeviceState> states)
    {
        var keys = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (DeviceState s in states)
        {
            if (s is not null && seen.Add(s.DeviceId) && _entries.ContainsKey(s.DeviceId))
            {
                keys.Add(s.DeviceId);
            }
        }

        if (seen.Add(PlaceholderId) && _entries.ContainsKey(PlaceholderId))
        {
            keys.Add(PlaceholderId);
        }

        // 作成失敗時に残した古いアイコンなど、表示対象外のものは最後に序数順で加える。
        keys.AddRange(_entries.Keys.Where(k => !seen.Contains(k)).OrderBy(k => k, StringComparer.Ordinal));
        return keys;
    }

    /// <summary>
    /// 通知する端末ごとに通知元のアイコン（キー）を決め、同じアイコンに集まった本文を改行で連結する（アイコンの初出順）。
    /// 端末自身のアイコンがあればそれ、無ければ iconKeys の先頭（placeholder を含む）。iconKeys が空なら空を返す。
    /// </summary>
    internal static IReadOnlyList<(string Key, string Body)> GroupLowBatteryNotifications(IReadOnlyList<DeviceState> toNotify, IReadOnlyList<string> iconKeys)
    {
        ArgumentNullException.ThrowIfNull(toNotify);
        ArgumentNullException.ThrowIfNull(iconKeys);

        if (iconKeys.Count == 0)
        {
            return Array.Empty<(string, string)>();
        }

        var available = new HashSet<string>(iconKeys, StringComparer.Ordinal);
        var order = new List<string>();
        var bodies = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (DeviceState state in toNotify)
        {
            if (state is null)
            {
                continue;
            }

            string key = available.Contains(state.DeviceId) ? state.DeviceId : iconKeys[0];
            if (!bodies.TryGetValue(key, out List<string>? lines))
            {
                lines = new List<string>();
                bodies[key] = lines;
                order.Add(key);
            }

            lines.Add(LowBatteryTracker.FormatMessage(state));
        }

        return order.Select(k => (k, string.Join("\n", bodies[k]))).ToList();
    }

    private void ApplyCore(IReadOnlyList<DeviceState> states)
    {
        int threshold = _settings.LowBatteryThreshold;
        int sizePx = SystemInformation.SmallIconSize.Width;

        // 表示対象（DeviceId 重複は先勝ち）。
        var targets = new List<(string Id, DeviceState? State)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (DeviceState s in states)
        {
            if (s is not null && seen.Add(s.DeviceId))
            {
                targets.Add((s.DeviceId, s));
            }
        }

        if (targets.Count == 0)
        {
            targets.Add((PlaceholderId, null));
        }

        bool placeholderOnly = targets.Count == 1 && targets[0].State is null;
        string placeholderText = _settings.ShowNoDevices ? TooltipFormatter.HiddenByUserText : TooltipFormatter.NoDevicesText;

        var keep = new HashSet<string>(targets.Select(t => t.Id), StringComparer.Ordinal);

        // 追加・更新（表示順）を先に行い、新しいアイコンを出してから古いもの（placeholder を含む）を消す。
        // こうすることで、切り替えの途中や作成失敗時にトレイのアイコンが 0 個になることを防ぐ。
        Exception? firstError = null;
        foreach ((string id, DeviceState? state) in targets)
        {
            try
            {
                if (state is null)
                {
                    UpsertPlaceholder(id, sizePx, placeholderText);
                }
                else
                {
                    UpsertDevice(id, state, threshold, sizePx);
                }
            }
            catch (Exception ex)
            {
                firstError ??= ex;
            }
        }

        // 表示対象のアイコンが 1 つも出せなかったら、placeholder を代わりに出して残す。
        // 既存の placeholder を残す場合もツールチップは必ず更新する（端末アイコンの代わりならエラー用の文言）。
        if (!targets.Any(t => _entries.ContainsKey(t.Id)))
        {
            try
            {
                UpsertPlaceholder(PlaceholderId, sizePx, placeholderOnly ? placeholderText : TooltipFormatter.IconErrorText);
            }
            catch (Exception ex)
            {
                firstError ??= ex;
            }

            keep.Add(PlaceholderId);
        }

        // 消えたデバイス（placeholder を含む）を除去。ただし全部消えてしまう場合は古いアイコンを残す。
        List<string> stale = _entries.Keys.Where(id => !keep.Contains(id)).ToList();
        if (stale.Count < _entries.Count)
        {
            foreach (string id in stale)
            {
                DisposeEntry(_entries[id]);
                _entries.Remove(id);
            }
        }

        if (firstError is not null)
        {
            AppLog.Error("トレイアイコンの作成・更新に失敗しました。", firstError);
        }
    }

    /// <summary>表示対象 0 件時（または端末アイコンを作れなかったとき）のアプリアイコン（共有インスタンス。破棄しない）。既にあればツールチップだけ更新する。</summary>
    private void UpsertPlaceholder(string id, int sizePx, string text)
    {
        if (_entries.TryGetValue(id, out Entry? entry))
        {
            entry.NotifyIcon.Text = text;
            return;
        }

        Icon icon;
        try
        {
            icon = AppIcon.GetShared(sizePx);
        }
        catch (Exception ex)
        {
            // 埋め込みアイコンが読めなくてもトレイから操作できるよう、システムのアイコンで代用する（共有なので破棄しない）。
            AppLog.Warn("アプリアイコンの読み込みに失敗したため、既定のアイコンを使います。", ex);
            icon = SystemIcons.Application;
        }

        NotifyIcon? notifyIcon = null;
        try
        {
            notifyIcon = new NotifyIcon
            {
                Icon = icon,
                Text = text,
                ContextMenuStrip = _menu,
            };
            AssignStableId(notifyIcon, id);
            notifyIcon.MouseClick += OnIconMouseClick;
            notifyIcon.Visible = true;
        }
        catch
        {
            notifyIcon?.Dispose();
            throw;
        }

        _entries[id] = new Entry(notifyIcon, icon, IntPtr.Zero, null, ownsIcon: false);
    }

    /// <summary>表示前の NotifyIcon に、キーごとに固定の uID を付ける（ピン留めを再起動・再接続後も保つため。<see cref="TrayIconIdentity"/>）。</summary>
    private void AssignStableId(NotifyIcon notifyIcon, string key)
    {
        var used = new HashSet<uint>();
        foreach ((string otherKey, Entry entry) in _entries)
        {
            if (otherKey != key && TrayIconIdentity.GetId(entry.NotifyIcon) is uint otherId)
            {
                used.Add(otherId);
            }
        }

        uint id = TrayIconIdentity.PickUnused(TrayIconIdentity.GetStableId(key, PlaceholderId), used);
        TrayIconIdentity.TryAssign(notifyIcon, id);
    }

    private void UpsertDevice(string id, DeviceState state, int threshold, int sizePx)
    {
        IconAppearance appearance = IconStyle.Get(state.BatteryPercent ?? 0, threshold);
        string text = TooltipFormatter.Format(state);

        if (_entries.TryGetValue(id, out Entry? entry))
        {
            if (entry.Appearance != appearance)
            {
                Icon newIcon = IconRenderer.Create(appearance, sizePx, out IntPtr newHIcon);
                Icon oldIcon = entry.Icon;
                IntPtr oldHIcon = entry.HIcon;
                bool oldOwned = entry.OwnsIcon;

                try
                {
                    entry.NotifyIcon.Icon = newIcon;
                }
                catch
                {
                    // 差し替えに失敗したら新しいアイコンを破棄し、古いアイコンを使い続ける。
                    newIcon.Dispose();
                    IconRenderer.Destroy(newHIcon);
                    throw;
                }

                if (oldOwned)
                {
                    oldIcon.Dispose();
                    IconRenderer.Destroy(oldHIcon);
                }

                entry.Icon = newIcon;
                entry.HIcon = newHIcon;
                entry.Appearance = appearance;
                entry.OwnsIcon = true;
            }

            entry.NotifyIcon.Text = text;
            return;
        }

        Icon icon = IconRenderer.Create(appearance, sizePx, out IntPtr hIcon);
        NotifyIcon? notifyIcon = null;
        try
        {
            notifyIcon = new NotifyIcon
            {
                Icon = icon,
                Text = text,
                ContextMenuStrip = _menu,
            };
            AssignStableId(notifyIcon, id);
            notifyIcon.MouseClick += OnIconMouseClick;
            notifyIcon.Visible = true;
        }
        catch
        {
            notifyIcon?.Dispose();
            icon.Dispose();
            IconRenderer.Destroy(hIcon);
            throw;
        }

        _entries[id] = new Entry(notifyIcon, icon, hIcon, appearance, ownsIcon: true);
    }

    private static void DisposeEntry(Entry entry)
    {
        try
        {
            entry.NotifyIcon.Visible = false;
            entry.NotifyIcon.Dispose();
        }
        catch (Exception ex)
        {
            AppLog.Warn("NotifyIcon の破棄に失敗しました。", ex);
        }

        // 共有アイコン（AppIcon.GetShared）は破棄しない。
        if (entry.OwnsIcon)
        {
            entry.Icon.Dispose();
            IconRenderer.Destroy(entry.HIcon);
        }

        entry.HIcon = IntPtr.Zero;
    }

    private sealed class Entry
    {
        public Entry(NotifyIcon notifyIcon, Icon icon, IntPtr hIcon, IconAppearance? appearance, bool ownsIcon)
        {
            NotifyIcon = notifyIcon;
            Icon = icon;
            HIcon = hIcon;
            Appearance = appearance;
            OwnsIcon = ownsIcon;
        }

        public NotifyIcon NotifyIcon { get; }

        public Icon Icon { get; set; }

        public IntPtr HIcon { get; set; }

        /// <summary>端末アイコンの見た目。アプリアイコン（0 件時）は null。</summary>
        public IconAppearance? Appearance { get; set; }

        /// <summary>Icon / HIcon をこの Entry が所有し、破棄する責任があるか。</summary>
        public bool OwnsIcon { get; set; }
    }
}
