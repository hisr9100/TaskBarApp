namespace TaskBarApp.Models;

/// <summary>デバイスの接続状態。</summary>
public enum ConnectionState
{
    Unknown = 0,
    Connected = 1,
    Disconnected = 2,
}

/// <summary>
/// プロバイダーが 1 デバイスについて取得したバッテリー読み取り結果。
/// </summary>
/// <param name="DeviceId">正規化済み BT アドレス（大文字 12 桁 hex、区切りなし。例 "001122AABBCC"）、または Logitech HID++ デバイスの "LOGI-{PID}-{インデックス}"。</param>
/// <param name="Name">表示名（不明なら DeviceId）。</param>
/// <param name="BatteryPercent">0-100。取れなければ null。</param>
/// <param name="Connection">接続状態。</param>
/// <param name="RetrievedAt">取得した時刻。</param>
/// <param name="Source">"PnP" / "GATT" 等。</param>
/// <param name="SourceTimestamp">デバイス側更新時刻（PnP pid7 FILETIME 等）。不明なら null。</param>
public sealed record BatteryReading(
    string DeviceId,
    string Name,
    int? BatteryPercent,
    ConnectionState Connection,
    DateTimeOffset RetrievedAt,
    string Source,
    DateTimeOffset? SourceTimestamp = null);
