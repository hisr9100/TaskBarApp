using TaskBarApp.Diagnostics;
using TaskBarApp.Models;
using Windows.Devices.Enumeration;
using Windows.Foundation;

namespace TaskBarApp.Providers;

/// <summary>
/// ペアリング済み BT デバイス（クラシック / BLE）の追加・削除・接続状態変化を DeviceWatcher で監視する。
/// Stop 後の再 Start はサポートしない。
/// </summary>
public sealed class BluetoothConnectionWatcher : IDeviceChangeSource
{
    private readonly object _sync = new();
    private readonly ConnectionTracker _tracker = new();
    private readonly List<WatcherSubscription> _watchers = new();
    private bool _started;
    private bool _stopped;
    private bool _disposed;

    public event EventHandler<DeviceChangedEventArgs>? DeviceChanged;

    public void Start()
    {
        lock (_sync)
        {
            if (_started || _stopped || _disposed)
            {
                return;
            }

            _started = true;
        }

        TryStartWatcher(() => PairedBluetoothDevice.ClassicSelector, isLowEnergy: false);
        TryStartWatcher(() => PairedBluetoothDevice.LowEnergySelector, isLowEnergy: true);
    }

    public void Stop()
    {
        List<WatcherSubscription> watchers;
        lock (_sync)
        {
            if (_stopped)
            {
                return;
            }

            _stopped = true;
            watchers = _watchers.ToList();
            _watchers.Clear();
        }

        foreach (WatcherSubscription subscription in watchers)
        {
            subscription.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        Stop();
        DeviceChanged = null;
    }

    private void TryStartWatcher(Func<string> selectorFactory, bool isLowEnergy)
    {
        try
        {
            DeviceWatcher watcher = DeviceInformation.CreateWatcher(
                selectorFactory(),
                PairedBluetoothDevice.RequestedProperties,
                DeviceInformationKind.AssociationEndpoint);
            var subscription = new WatcherSubscription(this, watcher, isLowEnergy);

            lock (_sync)
            {
                if (_stopped)
                {
                    subscription.Dispose();
                    return;
                }

                _watchers.Add(subscription);
            }

            watcher.Start();
        }
        catch (Exception ex)
        {
            AppLog.Error($"BluetoothConnectionWatcher: 監視の開始に失敗しました ({(isLowEnergy ? "LE" : "Classic")})。", ex);
        }
    }

    private void OnAdded(DeviceInformation info, bool isLowEnergy)
    {
        try
        {
            PairedBluetoothDevice? device = PairedBluetoothDevice.FromDeviceInformation(info, isLowEnergy);
            if (device is null)
            {
                return;
            }

            DeviceChangedEventArgs? args;
            lock (_sync)
            {
                args = _tracker.Upsert(info.Id, device.Address, device.Name, ToState(device.IsConnected));
            }

            Raise(args);
        }
        catch (Exception ex)
        {
            AppLog.Warn("BluetoothConnectionWatcher: Added の処理に失敗しました。", ex);
        }
    }

    private void OnUpdated(DeviceInformationUpdate update)
    {
        try
        {
            bool? isConnected = PairedBluetoothDevice.GetIsConnected(update.Properties);
            if (isConnected is null)
            {
                return;
            }

            DeviceChangedEventArgs? args;
            lock (_sync)
            {
                args = _tracker.UpdateConnection(update.Id, ToState(isConnected));
            }

            Raise(args);
        }
        catch (Exception ex)
        {
            AppLog.Warn("BluetoothConnectionWatcher: Updated の処理に失敗しました。", ex);
        }
    }

    private void OnRemoved(DeviceInformationUpdate update)
    {
        try
        {
            DeviceChangedEventArgs? args;
            lock (_sync)
            {
                args = _tracker.Remove(update.Id);
            }

            Raise(args);
        }
        catch (Exception ex)
        {
            AppLog.Warn("BluetoothConnectionWatcher: Removed の処理に失敗しました。", ex);
        }
    }

    private void Raise(DeviceChangedEventArgs? args)
    {
        if (args is null)
        {
            return;
        }

        lock (_sync)
        {
            if (_stopped || _disposed)
            {
                return;
            }
        }

        try
        {
            DeviceChanged?.Invoke(this, args);
        }
        catch (Exception ex)
        {
            AppLog.Error("BluetoothConnectionWatcher: DeviceChanged ハンドラで例外が発生しました。", ex);
        }
    }

    private static ConnectionState ToState(bool? isConnected) => isConnected switch
    {
        true => ConnectionState.Connected,
        false => ConnectionState.Disconnected,
        null => ConnectionState.Unknown,
    };

    /// <summary>
    /// 同じアドレスの複数エントリ（Classic / LE の AEP）の接続状態をまとめる。
    /// 1 つでも Connected なら Connected、すべて Disconnected なら Disconnected、それ以外（空を含む）は Unknown。
    /// </summary>
    internal static ConnectionState AggregateConnection(IEnumerable<ConnectionState> states)
    {
        ArgumentNullException.ThrowIfNull(states);

        bool any = false;
        bool allDisconnected = true;
        foreach (ConnectionState state in states)
        {
            any = true;
            if (state == ConnectionState.Connected)
            {
                return ConnectionState.Connected;
            }

            if (state != ConnectionState.Disconnected)
            {
                allDisconnected = false;
            }
        }

        return any && allDisconnected ? ConnectionState.Disconnected : ConnectionState.Unknown;
    }

    /// <summary>1 つの DeviceWatcher と購読ハンドラの組。Dispose で Stop と購読解除。</summary>
    private sealed class WatcherSubscription : IDisposable
    {
        private readonly DeviceWatcher _watcher;
        private readonly TypedEventHandler<DeviceWatcher, DeviceInformation> _added;
        private readonly TypedEventHandler<DeviceWatcher, DeviceInformationUpdate> _updated;
        private readonly TypedEventHandler<DeviceWatcher, DeviceInformationUpdate> _removed;
        private readonly TypedEventHandler<DeviceWatcher, object> _enumerationCompleted;
        private readonly TypedEventHandler<DeviceWatcher, object> _stoppedHandler;
        private int _disposed;

        public WatcherSubscription(BluetoothConnectionWatcher owner, DeviceWatcher watcher, bool isLowEnergy)
        {
            _watcher = watcher;
            string kind = isLowEnergy ? "LE" : "Classic";

            // Added を購読しないと Updated が来ないので、全イベントを購読してから Start する。
            _added = (_, info) => owner.OnAdded(info, isLowEnergy);
            _updated = (_, update) => owner.OnUpdated(update);
            _removed = (_, update) => owner.OnRemoved(update);
            _enumerationCompleted = (_, _) => AppLog.Info($"BluetoothConnectionWatcher: 初回列挙完了 ({kind})。");
            _stoppedHandler = (_, _) => AppLog.Info($"BluetoothConnectionWatcher: 停止 ({kind})。");

            _watcher.Added += _added;
            _watcher.Updated += _updated;
            _watcher.Removed += _removed;
            _watcher.EnumerationCompleted += _enumerationCompleted;
            _watcher.Stopped += _stoppedHandler;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                DeviceWatcherStatus status = _watcher.Status;
                if (status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
                {
                    _watcher.Stop();
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("BluetoothConnectionWatcher: DeviceWatcher.Stop に失敗しました。", ex);
            }

            try
            {
                _watcher.Added -= _added;
                _watcher.Updated -= _updated;
                _watcher.Removed -= _removed;
                _watcher.EnumerationCompleted -= _enumerationCompleted;
                _watcher.Stopped -= _stoppedHandler;
            }
            catch (Exception ex)
            {
                AppLog.Warn("BluetoothConnectionWatcher: 購読解除に失敗しました。", ex);
            }
        }
    }
}

/// <summary>
/// AEP Id 単位の接続状態を保持し、アドレス単位にまとめた通知を決める。スレッドセーフではない（呼び出し側でロックする）。
/// </summary>
internal sealed class ConnectionTracker
{
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ConnectionState> _lastNotified = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>エントリを追加（既存なら置き換え）する。通知すべきなら引数を返す。</summary>
    public DeviceChangedEventArgs? Upsert(string aepId, string address, string? name, ConnectionState connection)
    {
        ArgumentNullException.ThrowIfNull(aepId);
        ArgumentNullException.ThrowIfNull(address);

        string? oldAddress = _entries.TryGetValue(aepId, out Entry? old) ? old.Address : null;
        _entries[aepId] = new Entry(address, name ?? string.Empty, connection);

        DeviceChangedEventArgs? args;
        if (!_lastNotified.ContainsKey(address))
        {
            ConnectionState aggregated = Aggregate(address);
            _lastNotified[address] = aggregated;
            args = new DeviceChangedEventArgs(address, FindName(address), aggregated, DeviceChangeKind.Added);
        }
        else
        {
            args = Reevaluate(address);
        }

        // 同じ AEP Id のアドレスが変わった場合（通常は起きない）は旧アドレス側も整理する。
        if (oldAddress is not null && !string.Equals(oldAddress, address, StringComparison.OrdinalIgnoreCase))
        {
            AfterRemoval(oldAddress);
        }

        return args;
    }

    /// <summary>エントリの接続状態を更新する。未知の AEP Id なら何もしない。</summary>
    public DeviceChangedEventArgs? UpdateConnection(string aepId, ConnectionState connection)
    {
        ArgumentNullException.ThrowIfNull(aepId);

        if (!_entries.TryGetValue(aepId, out Entry? entry) || entry.Connection == connection)
        {
            return null;
        }

        _entries[aepId] = entry with { Connection = connection };
        return Reevaluate(entry.Address);
    }

    /// <summary>
    /// エントリを削除する。そのアドレスのエントリがすべて消えたら Removed、
    /// 残りがあれば残りでまとめ直した値が変わった時だけ Updated を返す。
    /// </summary>
    public DeviceChangedEventArgs? Remove(string aepId)
    {
        ArgumentNullException.ThrowIfNull(aepId);

        if (!_entries.Remove(aepId, out Entry? entry))
        {
            return null;
        }

        return AfterRemoval(entry.Address, entry.Name);
    }

    private DeviceChangedEventArgs? AfterRemoval(string address, string? removedName = null)
    {
        if (!_entries.Values.Any(e => string.Equals(e.Address, address, StringComparison.OrdinalIgnoreCase)))
        {
            _lastNotified.Remove(address);
            return new DeviceChangedEventArgs(address, NullIfEmpty(removedName), ConnectionState.Disconnected, DeviceChangeKind.Removed);
        }

        return Reevaluate(address);
    }

    private DeviceChangedEventArgs? Reevaluate(string address)
    {
        ConnectionState aggregated = Aggregate(address);
        if (_lastNotified.TryGetValue(address, out ConnectionState last) && last == aggregated)
        {
            return null;
        }

        _lastNotified[address] = aggregated;
        return new DeviceChangedEventArgs(address, FindName(address), aggregated, DeviceChangeKind.Updated);
    }

    private ConnectionState Aggregate(string address) => BluetoothConnectionWatcher.AggregateConnection(
        _entries.Values
            .Where(e => string.Equals(e.Address, address, StringComparison.OrdinalIgnoreCase))
            .Select(e => e.Connection));

    private string? FindName(string address) => _entries.Values
        .Where(e => string.Equals(e.Address, address, StringComparison.OrdinalIgnoreCase))
        .Select(e => NullIfEmpty(e.Name))
        .FirstOrDefault(n => n is not null);

    private static string? NullIfEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    private sealed record Entry(string Address, string Name, ConnectionState Connection);
}
