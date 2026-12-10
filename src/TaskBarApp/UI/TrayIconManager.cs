using System.Diagnostics;
using System.Drawing;
using TaskBarApp.Core;
using TaskBarApp.Diagnostics;
using TaskBarApp.Models;
using TaskBarApp.Settings;

namespace TaskBarApp.UI;

/// <summary>デバイスごとの通知領域アイコンを管理する。UI スレッド専用（StatesChanged は任意スレッドから受ける）。</summary>
public sealed class TrayIconManager : IDisposable
{
    private const string PlaceholderId = "__placeholder__";

    private readonly IDeviceStateManager _manager;
    private readonly AppSettings _settings;
    private readonly string _settingsFilePath;
    private readonly SynchronizationContext _ui;
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly ContextMenuStrip _menu;

    private volatile bool _disposed;
    private bool _shown;

    public TrayIconManager(IDeviceStateManager manager, AppSettings settings, string settingsFilePath, SynchronizationContext uiContext)
    {
        _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _settingsFilePath = settingsFilePath ?? throw new ArgumentNullException(nameof(settingsFilePath));
        _ui = uiContext ?? throw new ArgumentNullException(nameof(uiContext));
        _menu = BuildMenu();
    }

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

        IReadOnlyList<DeviceState> snapshot;
        try
        {
            snapshot = _manager.GetSnapshot();
        }
        catch (Exception ex)
        {
            AppLog.Error("スナップショットの取得に失敗しました。", ex);
            snapshot = Array.Empty<DeviceState>();
        }

        Apply(snapshot);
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

        foreach (Entry entry in _entries.Values)
        {
            DisposeEntry(entry);
        }

        _entries.Clear();
        _menu.Dispose();
    }

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem($"TaskBarApp v{AppVersion.Display}") { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("今すぐ更新", null, (_, _) => OnRefreshClicked());
        menu.Items.Add("設定", null, (_, _) => OpenSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("終了", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));

        // TODO: Windows 起動時の自動起動（HKCU\Software\Microsoft\Windows\CurrentVersion\Run）
        return menu;
    }

    private void OnRefreshClicked()
    {
        try
        {
            _manager.RequestRefresh();
        }
        catch (Exception ex)
        {
            AppLog.Error("更新要求に失敗しました。", ex);
        }
    }

    private void OpenSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo(_settingsFilePath) { UseShellExecute = true })?.Dispose();
            return;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"設定ファイルを既定のアプリで開けませんでした: {_settingsFilePath}", ex);
        }

        try
        {
            var psi = new ProcessStartInfo("notepad.exe") { UseShellExecute = true };
            psi.ArgumentList.Add(_settingsFilePath);
            Process.Start(psi)?.Dispose();
        }
        catch (Exception ex)
        {
            AppLog.Error($"設定ファイルをメモ帳で開けませんでした: {_settingsFilePath}", ex);
        }
    }

    private void OnStatesChanged(object? sender, DeviceStatesChangedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        IReadOnlyList<DeviceState> states = e.States;
        _ui.Post(_ => Apply(states), null);
    }

    /// <summary>UI スレッドでのみ呼ぶ。</summary>
    private void Apply(IReadOnlyList<DeviceState> states)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            ApplyCore(states ?? Array.Empty<DeviceState>());
        }
        catch (Exception ex)
        {
            AppLog.Error("トレイアイコンの更新に失敗しました。", ex);
        }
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

        var keep = new HashSet<string>(targets.Select(t => t.Id), StringComparer.Ordinal);

        // 消えたデバイス（placeholder を含む）を先に除去。
        foreach (string id in _entries.Keys.Where(id => !keep.Contains(id)).ToList())
        {
            DisposeEntry(_entries[id]);
            _entries.Remove(id);
        }

        // 追加・更新（表示順）。
        foreach ((string id, DeviceState? state) in targets)
        {
            IconAppearance appearance = IconStyle.Get(state, threshold);
            string text = TooltipFormatter.Format(state);

            if (_entries.TryGetValue(id, out Entry? entry))
            {
                if (entry.Appearance != appearance)
                {
                    Icon newIcon = IconRenderer.Create(appearance, sizePx, out IntPtr newHIcon);
                    Icon oldIcon = entry.Icon;
                    IntPtr oldHIcon = entry.HIcon;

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

                    oldIcon.Dispose();
                    IconRenderer.Destroy(oldHIcon);

                    entry.Icon = newIcon;
                    entry.HIcon = newHIcon;
                    entry.Appearance = appearance;
                }

                entry.NotifyIcon.Text = text;
            }
            else
            {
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
                    notifyIcon.Visible = true;
                }
                catch
                {
                    notifyIcon?.Dispose();
                    icon.Dispose();
                    IconRenderer.Destroy(hIcon);
                    throw;
                }

                _entries[id] = new Entry(notifyIcon, icon, hIcon, appearance);
            }
        }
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

        entry.Icon.Dispose();
        IconRenderer.Destroy(entry.HIcon);
        entry.HIcon = IntPtr.Zero;
    }

    private sealed class Entry
    {
        public Entry(NotifyIcon notifyIcon, Icon icon, IntPtr hIcon, IconAppearance appearance)
        {
            NotifyIcon = notifyIcon;
            Icon = icon;
            HIcon = hIcon;
            Appearance = appearance;
        }

        public NotifyIcon NotifyIcon { get; }

        public Icon Icon { get; set; }

        public IntPtr HIcon { get; set; }

        public IconAppearance Appearance { get; set; }
    }
}
