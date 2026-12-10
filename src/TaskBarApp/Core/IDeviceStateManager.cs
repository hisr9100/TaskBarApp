using TaskBarApp.Models;
using TaskBarApp.Settings;

namespace TaskBarApp.Core;

/// <summary>プロバイダーの結果を集約し、表示対象デバイスの状態を管理する。</summary>
public interface IDeviceStateManager : IDisposable
{
    /// <summary>任意スレッドから発火。UI 側でマーシャリングすること。</summary>
    event EventHandler<DeviceStatesChangedEventArgs>? StatesChanged;

    /// <summary>表示対象（フィルタ済み）の現在状態。スレッドセーフ。</summary>
    IReadOnlyList<DeviceState> GetSnapshot();

    /// <summary>このセッションで一度でも残量が取れた全デバイス（TargetDevices・接続状態で絞らない）。名前（大小無視）→DeviceId 順。スレッドセーフ。</summary>
    IReadOnlyList<DeviceState> GetKnownDevices();

    /// <summary>設定を差し替える（内部で SettingsStore.Normalize したコピーを保持）。スナップショットを再計算し、変化があれば呼び出しスレッドで同期的に StatesChanged を発火。RefreshIntervalSeconds も即時反映する（定期更新タイマーを新しい間隔で再始動。即時更新はしない）。</summary>
    void ApplySettings(AppSettings settings);

    /// <summary>監視開始＋即時 1 回目更新＋定期更新開始。2 回目以降は無視。</summary>
    void Start();

    /// <summary>即時更新（完了まで待てる）。直列化される。</summary>
    Task RefreshNowAsync(CancellationToken cancellationToken = default);

    /// <summary>間引き付き更新要求（fire-and-forget、既定 3 秒 debounce）。</summary>
    void RequestRefresh();
}
