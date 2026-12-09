using TaskBarApp.Models;

namespace TaskBarApp.Providers;

/// <summary>v1 用の空実装。常に空リストを返す。</summary>
public sealed class LogitechBatteryProviderStub : ILogitechBatteryProvider
{
    public string Name => "Logitech";

    public Task<IReadOnlyList<BatteryReading>> GetBatteryLevelsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // TODO v1.1: HID++ 2.0 (feature 0x1000 Battery Status / 0x1004 Unified Battery) で実装する。
        return Task.FromResult<IReadOnlyList<BatteryReading>>(Array.Empty<BatteryReading>());
    }
}
