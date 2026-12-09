namespace TaskBarApp.Settings;

/// <summary>アプリ設定。</summary>
public sealed class AppSettings
{
    public const int DefaultLowBatteryThreshold = 20;
    public const int DefaultRefreshIntervalSeconds = 60;
    public const int MinRefreshIntervalSeconds = 10;

    /// <summary>
    /// 表示対象。BT アドレス（区切り有無・大小不問）または表示名の完全一致（大小不問）。
    /// 空なら残量が取れた全デバイス。
    /// </summary>
    public List<string> TargetDevices { get; set; } = new();

    public int LowBatteryThreshold { get; set; } = DefaultLowBatteryThreshold;

    public int RefreshIntervalSeconds { get; set; } = DefaultRefreshIntervalSeconds;

    /// <summary>PnP で値が無い BLE デバイスに GATT を試すか。</summary>
    public bool EnableGattFallback { get; set; } = true;
}
