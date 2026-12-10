namespace TaskBarApp.Providers;

/// <summary>
/// Logitech デバイスの残量取得元。
/// </summary>
public interface ILogitechBatteryProvider : IBatteryProvider
{
    // 実装: LogitechBatteryProvider（LIGHTSPEED / Unifying レシーバー経由・USB 直結の HID++ 2.0）。
}
