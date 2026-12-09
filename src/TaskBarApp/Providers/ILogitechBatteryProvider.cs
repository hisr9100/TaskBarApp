namespace TaskBarApp.Providers;

/// <summary>
/// Logitech デバイスの残量取得元。
/// </summary>
public interface ILogitechBatteryProvider : IBatteryProvider
{
    // TODO v1.1: Lightspeed レシーバー経由 HID++ 2.0 (feature 0x1000/0x1004) で G PRO SUPERLIGHT の残量取得
}
