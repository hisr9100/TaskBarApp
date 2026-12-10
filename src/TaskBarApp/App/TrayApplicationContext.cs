using TaskBarApp.Core;
using TaskBarApp.Diagnostics;
using TaskBarApp.Providers;
using TaskBarApp.Settings;
using TaskBarApp.UI;

namespace TaskBarApp.App;

/// <summary>常駐モードの組み立て（設定 → Provider → StateManager → トレイ）と後始末。</summary>
// TODO: settings.json の手編集の即時反映（FileSystemWatcher）。設定ウィンドウからの変更は即時反映済み。
internal sealed class TrayApplicationContext : ApplicationContext
{
    private TrayIconManager? _tray;
    private DeviceStateManager? _manager;
    private bool _cleanedUp;

    public TrayApplicationContext()
    {
        SynchronizationContext uiContext = SynchronizationContext.Current
            ?? throw new InvalidOperationException(
                "SynchronizationContext.Current が null です。UI スレッドで WindowsFormsSynchronizationContext を設定してから生成してください。");

        var store = new SettingsStore(SettingsStore.DefaultFilePath);
        AppSettings settings = SettingsStore.Normalize(store.LoadOrCreate());

        // 自動起動の登録を設定にそろえる（exe の場所が変わっていれば今の exe に付け替える）。失敗しても常駐は続ける。
        AutoStart.TrySyncCurrentUser(settings.StartWithWindows, out _);

        var providers = new List<IBatteryProvider> { new PnpBatteryProvider() };
        if (settings.EnableGattFallback)
        {
            providers.Add(new GattBatteryProvider());
        }

        // GATT の要否判定（それまでの結果が 0 件なら試す）に影響しないよう、Logitech は最後に置く。
        providers.Add(new LogitechBatteryProvider());

        var watcher = new BluetoothConnectionWatcher();
        try
        {
            _manager = new DeviceStateManager(providers, watcher, settings);
        }
        catch
        {
            watcher.Dispose();
            throw;
        }

        try
        {
            _tray = new TrayIconManager(
                _manager,
                settings,
                store,
                uiContext,
                enabled => AutoStart.TrySyncCurrentUser(enabled, out Exception? error) ? null : error);
            _tray.ExitRequested += OnExitRequested;
            _tray.Show();
            _manager.Start();
        }
        catch
        {
            Cleanup();
            throw;
        }

        AppLog.Info($"起動しました。Providers={string.Join(",", providers.Select(p => p.Name))}, Settings={store.FilePath}");
    }

    private void OnExitRequested(object? sender, EventArgs e) => ExitThread();

    protected override void ExitThreadCore()
    {
        Cleanup();
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Cleanup();
        }

        base.Dispose(disposing);
    }

    private void Cleanup()
    {
        if (_cleanedUp)
        {
            return;
        }

        _cleanedUp = true;

        if (_tray is not null)
        {
            _tray.ExitRequested -= OnExitRequested;
            try
            {
                _tray.Dispose();
            }
            catch (Exception ex)
            {
                AppLog.Warn("TrayIconManager の破棄で例外が発生しました。", ex);
            }

            _tray = null;
        }

        if (_manager is not null)
        {
            try
            {
                // BluetoothConnectionWatcher も DeviceStateManager.Dispose 内で破棄される。
                _manager.Dispose();
            }
            catch (Exception ex)
            {
                AppLog.Warn("DeviceStateManager の破棄で例外が発生しました。", ex);
            }

            _manager = null;
        }

        AppLog.Info("終了処理が完了しました。");
    }
}
