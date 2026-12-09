using TaskBarApp.Models;

namespace TaskBarApp.Providers;

/// <summary>バッテリー残量の取得元。</summary>
public interface IBatteryProvider
{
    /// <summary>"PnP" / "GATT" など。</summary>
    string Name { get; }

    /// <summary>
    /// 既知デバイスの読み取り結果。残量が取れないデバイスは BatteryPercent=null で含めてよい。
    /// OperationCanceledException 以外は投げない。
    /// </summary>
    Task<IReadOnlyList<BatteryReading>> GetBatteryLevelsAsync(CancellationToken cancellationToken);
}

/// <summary>--dump 用。直近の取得の詳細（対象ノード、DEVPROPTYPE、CR コード等）を行で返す。</summary>
public interface IDiagnosticSource
{
    IReadOnlyList<string> GetDiagnosticLines();
}
