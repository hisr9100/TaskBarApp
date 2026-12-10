using TaskBarApp.Diagnostics;
using TaskBarApp.Models;
using TaskBarApp.Providers;
using TaskBarApp.Settings;

namespace TaskBarApp.Core;

/// <summary>
/// プロバイダーの結果を集約し、表示対象デバイスの状態を管理する。
/// </summary>
public sealed class DeviceStateManager : IDeviceStateManager
{
    private const string GattProviderName = "GATT";

    private static readonly TimeSpan DebounceDelay = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ConnectedFollowUpDelay = TimeSpan.FromSeconds(10);

    private readonly IReadOnlyList<IBatteryProvider> _providers;
    private readonly IDeviceChangeSource? _changeSource;
    private volatile AppSettings _settings;
    private readonly TimeProvider _timeProvider;

    private readonly object _lock = new();
    private readonly Dictionary<string, DeviceState> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, WatcherConnection> _watcherConnections = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private readonly ITimer _debounceTimer;
    private readonly ITimer _connectedFollowUpTimer;

    private IReadOnlyList<DeviceState> _snapshot = Array.Empty<DeviceState>();
    private PeriodicTimer? _loopTimer;
    private long _watcherSequence;
    private bool _debouncePending;
    private bool _disposed;
    private int _started;

    public DeviceStateManager(
        IReadOnlyList<IBatteryProvider> providers,
        IDeviceChangeSource? changeSource,
        AppSettings settings,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(providers);
        ArgumentNullException.ThrowIfNull(settings);

        _providers = providers;
        _changeSource = changeSource;
        _settings = settings;
        _timeProvider = timeProvider ?? TimeProvider.System;

        _debounceTimer = _timeProvider.CreateTimer(OnDebounceTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _connectedFollowUpTimer = _timeProvider.CreateTimer(OnConnectedFollowUpTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        if (_changeSource is not null)
        {
            _changeSource.DeviceChanged += OnDeviceChanged;
        }
    }

    /// <inheritdoc />
    public event EventHandler<DeviceStatesChangedEventArgs>? StatesChanged;

    /// <inheritdoc />
    public IReadOnlyList<DeviceState> GetSnapshot()
    {
        lock (_lock)
        {
            return _snapshot;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<DeviceState> GetKnownDevices()
    {
        lock (_lock)
        {
            return _states.Values
                .Where(d => d.LastUpdated is not null)
                .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(d => d.DeviceId, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    /// <inheritdoc />
    public void ApplySettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        AppSettings copy = SettingsStore.Normalize(settings);

        IReadOnlyList<DeviceState>? changed;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _settings = copy;

            // 定期更新タイマーが動いていれば新しい間隔で再始動する（同じ間隔なら触らない）。
            if (_loopTimer is not null)
            {
                TimeSpan period = TimeSpan.FromSeconds(ClampRefreshIntervalSeconds(copy.RefreshIntervalSeconds));
                if (_loopTimer.Period != period)
                {
                    _loopTimer.Period = period;
                }
            }

            changed = UpdateSnapshotLocked();
        }

        RaiseStatesChanged(changed);
    }

    /// <summary>実行中の定期更新タイマーの間隔（未開始・終了後は null）。テスト用。</summary>
    internal TimeSpan? CurrentRefreshPeriod
    {
        get
        {
            lock (_lock)
            {
                return _loopTimer?.Period;
            }
        }
    }

    /// <inheritdoc />
    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) == 1)
        {
            return;
        }

        CancellationToken token;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            token = _cts.Token;
        }

        try
        {
            _changeSource?.Start();
        }
        catch (Exception ex)
        {
            AppLog.Error("Failed to start device change source.", ex);
        }

        _ = Task.Run(() => RunLoopAsync(token));
    }

    /// <inheritdoc />
    public async Task RefreshNowAsync(CancellationToken cancellationToken = default)
    {
        CancellationToken lifetime;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            lifetime = _cts.Token;
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime);
        CancellationToken token = linked.Token;

        await _refreshGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            long refreshStartSequence;
            lock (_lock)
            {
                refreshStartSequence = _watcherSequence;
            }

            var readings = new List<BatteryReading>();

            foreach (IBatteryProvider provider in _providers)
            {
                token.ThrowIfCancellationRequested();

                if (string.Equals(provider.Name, GattProviderName, StringComparison.OrdinalIgnoreCase)
                    && !ShouldRunGatt(readings))
                {
                    continue;
                }

                try
                {
                    IReadOnlyList<BatteryReading>? result =
                        await provider.GetBatteryLevelsAsync(token).ConfigureAwait(false);
                    if (result is not null)
                    {
                        readings.AddRange(result.Where(r => r is not null));
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    AppLog.Warn($"Battery provider '{provider.Name}' failed.", ex);
                }
            }

            IReadOnlyList<BatteryReading> merged = ReadingMerger.Merge(readings);

            IReadOnlyList<DeviceState>? changed;
            lock (_lock)
            {
                if (_disposed)
                {
                    return;
                }

                foreach (BatteryReading reading in merged)
                {
                    _states.TryGetValue(reading.DeviceId, out DeviceState? previous);
                    ConnectionState? watcher = TakeWatcherConnectionLocked(reading, refreshStartSequence);

                    DeviceState next = ReadingMerger.Apply(previous, reading, watcher);

                    if (previous is not null && !string.Equals(previous.DeviceId, next.DeviceId, StringComparison.Ordinal))
                    {
                        _states.Remove(previous.DeviceId);
                    }

                    _states[next.DeviceId] = next;
                }

                changed = UpdateSnapshotLocked();
            }

            RaiseStatesChanged(changed);
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    /// <inheritdoc />
    public void RequestRefresh()
    {
        lock (_lock)
        {
            if (_disposed || _debouncePending)
            {
                return;
            }

            _debouncePending = true;
            _debounceTimer.Change(DebounceDelay, Timeout.InfiniteTimeSpan);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        try
        {
            _cts.Cancel();
        }
        catch (Exception ex)
        {
            AppLog.Warn("Error while cancelling DeviceStateManager.", ex);
        }

        _debounceTimer.Dispose();
        _connectedFollowUpTimer.Dispose();

        if (_changeSource is not null)
        {
            _changeSource.DeviceChanged -= OnDeviceChanged;
            try
            {
                _changeSource.Dispose();
            }
            catch (Exception ex)
            {
                AppLog.Warn("Error while disposing device change source.", ex);
            }
        }

        // _cts / _refreshGate は実行中の更新が参照している可能性があるため Dispose しない（GC に任せる）。
    }

    private bool ShouldRunGatt(List<BatteryReading> readingsSoFar)
    {
        if (!_settings.EnableGattFallback)
        {
            return false;
        }

        // それまでのプロバイダーが失敗/0 件なら判断材料がないため GATT を試す（予備機能として働かせる）。
        IReadOnlyList<BatteryReading> merged = ReadingMerger.Merge(readingsSoFar);
        if (merged.Count == 0)
        {
            return true;
        }

        // 接続中なのに残量が取れていないデバイスがある時だけ GATT を試す（未接続機器への問い合わせを避ける）。
        lock (_lock)
        {
            return merged.Any(r => r.BatteryPercent is null && EffectiveConnectionLocked(r) == ConnectionState.Connected);
        }
    }

    /// <summary>取得結果の接続状態が不明なら監視値で補う。_lock 内で呼ぶこと。</summary>
    private ConnectionState EffectiveConnectionLocked(BatteryReading reading)
    {
        if (reading.Connection != ConnectionState.Unknown)
        {
            return reading.Connection;
        }

        return _watcherConnections.TryGetValue(reading.DeviceId, out WatcherConnection w)
            ? w.Connection
            : ConnectionState.Unknown;
    }

    /// <summary>
    /// ReadingMerger.Apply に渡す監視値を決める。_lock 内で呼ぶこと。
    /// 監視値は次回取得までのつなぎなので、取得結果の接続状態が分かればそれを優先して監視値を捨てる。
    /// ただし取得中に届いた監視値（取得結果より新しい）は優先して残す。
    /// </summary>
    private ConnectionState? TakeWatcherConnectionLocked(BatteryReading reading, long refreshStartSequence)
    {
        if (!_watcherConnections.TryGetValue(reading.DeviceId, out WatcherConnection w))
        {
            return null;
        }

        if (w.Sequence > refreshStartSequence || reading.Connection == ConnectionState.Unknown)
        {
            return w.Connection;
        }

        _watcherConnections.Remove(reading.DeviceId);
        return null;
    }

    /// <summary>更新間隔（秒）を下限・上限に収める。</summary>
    internal static int ClampRefreshIntervalSeconds(int seconds)
        => Math.Clamp(seconds, AppSettings.MinRefreshIntervalSeconds, SettingsStore.MaxRefreshIntervalSeconds);

    private async Task RunLoopAsync(CancellationToken token)
    {
        try
        {
            await RefreshNowAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            AppLog.Error("Initial refresh failed.", ex);
        }

        PeriodicTimer timer;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            int seconds = ClampRefreshIntervalSeconds(_settings.RefreshIntervalSeconds);
            timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds), _timeProvider);
            _loopTimer = timer;
        }

        try
        {
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                try
                {
                    await RefreshNowAsync(token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    AppLog.Error("Periodic refresh failed.", ex);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // 終了。
        }
        catch (Exception ex)
        {
            AppLog.Error("Refresh loop terminated unexpectedly.", ex);
        }
        finally
        {
            lock (_lock)
            {
                if (ReferenceEquals(_loopTimer, timer))
                {
                    _loopTimer = null;
                }
            }

            timer.Dispose();
        }
    }

    private void OnDebounceTimer(object? state)
    {
        lock (_lock)
        {
            _debouncePending = false;
            if (_disposed)
            {
                return;
            }
        }

        _ = RefreshSafeAsync("Debounced refresh");
    }

    private void OnConnectedFollowUpTimer(object? state)
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }
        }

        _ = RefreshSafeAsync("Follow-up refresh after connection");
    }

    private async Task RefreshSafeAsync(string context)
    {
        try
        {
            await RefreshNowAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Dispose によるキャンセル。
        }
        catch (Exception ex)
        {
            AppLog.Error($"{context} failed.", ex);
        }
    }

    private void OnDeviceChanged(object? sender, DeviceChangedEventArgs e)
    {
        try
        {
            if (e is null || string.IsNullOrWhiteSpace(e.DeviceId))
            {
                return;
            }

            ConnectionState connection = e.Kind == DeviceChangeKind.Removed
                ? ConnectionState.Disconnected
                : e.Connection;

            IReadOnlyList<DeviceState>? changed;
            lock (_lock)
            {
                if (_disposed)
                {
                    return;
                }

                if (connection == ConnectionState.Unknown)
                {
                    // 不明な通知で既知の接続状態を上書きしない。
                    _watcherConnections.Remove(e.DeviceId);
                }
                else
                {
                    _watcherConnections[e.DeviceId] = new WatcherConnection(connection, ++_watcherSequence);
                }

                if (connection != ConnectionState.Unknown
                    && _states.TryGetValue(e.DeviceId, out DeviceState? current)
                    && current.Connection != connection)
                {
                    _states[current.DeviceId] = current with { Connection = connection };
                }

                changed = UpdateSnapshotLocked();
            }

            RaiseStatesChanged(changed);

            RequestRefresh();

            if (connection == ConnectionState.Connected)
            {
                // 接続直後は残量プロパティが遅れて付くため、少し後にもう 1 回更新する。
                lock (_lock)
                {
                    if (!_disposed)
                    {
                        _connectedFollowUpTimer.Change(ConnectedFollowUpDelay, Timeout.InfiniteTimeSpan);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Failed to handle device change.", ex);
        }
    }

    /// <summary>スナップショットを再計算し、変化があれば新しいスナップショットを返す。_lock 内で呼ぶこと。</summary>
    private IReadOnlyList<DeviceState>? UpdateSnapshotLocked()
    {
        AppSettings settings = _settings;
        IReadOnlyList<string> targets = (IReadOnlyList<string>?)settings.TargetDevices ?? Array.Empty<string>();
        IReadOnlyList<DeviceState> next = DeviceFilter.Apply(_states.Values, targets, settings.ShowNoDevices);

        if (next.SequenceEqual(_snapshot))
        {
            return null;
        }

        _snapshot = next;
        return next;
    }

    private void RaiseStatesChanged(IReadOnlyList<DeviceState>? states)
    {
        if (states is null)
        {
            return;
        }

        EventHandler<DeviceStatesChangedEventArgs>? handler = StatesChanged;
        if (handler is null)
        {
            return;
        }

        var args = new DeviceStatesChangedEventArgs(states);
        foreach (EventHandler<DeviceStatesChangedEventArgs> h in handler.GetInvocationList().Cast<EventHandler<DeviceStatesChangedEventArgs>>())
        {
            try
            {
                h(this, args);
            }
            catch (Exception ex)
            {
                AppLog.Error("StatesChanged handler threw an exception.", ex);
            }
        }
    }

    /// <summary>監視で得た接続状態と、届いた順序を表す連番。</summary>
    private readonly record struct WatcherConnection(ConnectionState Connection, long Sequence);
}
