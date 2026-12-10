namespace TaskBarApp.Settings;

/// <summary>アプリ設定。</summary>
public sealed class AppSettings
{
    public const int DefaultLowBatteryThreshold = 20;
    public const int DefaultRefreshIntervalSeconds = 60;
    public const int MinRefreshIntervalSeconds = 10;

    /// <summary>
    /// 表示対象。BT アドレス（区切り有無・大小不問）または表示名の完全一致（大小不問）。
    /// null/空なら残量が取れた全デバイス（ShowNoDevices が false のとき）。
    /// </summary>
    public List<string> TargetDevices { get; set; } = new();

    /// <summary>true なら TargetDevices に関係なく何も表示しない。既定 false。</summary>
    public bool ShowNoDevices { get; set; }

    public int LowBatteryThreshold { get; set; } = DefaultLowBatteryThreshold;

    public int RefreshIntervalSeconds { get; set; } = DefaultRefreshIntervalSeconds;

    /// <summary>PnP で値が無い BLE デバイスに GATT を試すか。</summary>
    public bool EnableGattFallback { get; set; } = true;

    /// <summary>Windows 起動時に自動で起動するか（HKCU の Run に登録）。既定 true。</summary>
    public bool StartWithWindows { get; set; } = true;

    /// <summary>表示中の端末の残量が LowBatteryThreshold 以下になったら通知するか。既定 false（設定画面でオンにする）。</summary>
    public bool NotifyLowBattery { get; set; }
}
