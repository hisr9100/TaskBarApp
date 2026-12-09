using TaskBarApp.Models;

namespace TaskBarApp.Core;

/// <summary>プロバイダーの結果を集約し、表示対象デバイスの状態を管理する。</summary>
public interface IDeviceStateManager : IDisposable
{
    /// <summary>任意スレッドから発火。UI 側でマーシャリングすること。</summary>
    event EventHandler<DeviceStatesChangedEventArgs>? StatesChanged;

    /// <summary>表示対象（フィルタ済み）の現在状態。スレッドセーフ。</summary>
    IReadOnlyList<DeviceState> GetSnapshot();

    /// <summary>監視開始＋即時 1 回目更新＋定期更新開始。2 回目以降は無視。</summary>
    void Start();

    /// <summary>即時更新（完了まで待てる）。直列化される。</summary>
    Task RefreshNowAsync(CancellationToken cancellationToken = default);

    /// <summary>間引き付き更新要求（fire-and-forget、既定 3 秒 debounce）。</summary>
    void RequestRefresh();
}
