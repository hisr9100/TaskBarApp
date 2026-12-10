namespace TaskBarApp.Models;

/// <summary>
/// 表示用に集約されたデバイスの現在状態。
/// </summary>
/// <param name="DeviceId">正規化済み BT アドレス（大文字 12 桁 hex、区切りなし）、または "LOGI-{PID}-{インデックス}"。</param>
/// <param name="Name">表示名。</param>
/// <param name="BatteryPercent">0-100。不明なら null。</param>
/// <param name="Connection">接続状態。</param>
/// <param name="LastUpdated">残量を最後に取れた時刻（SourceTimestamp ?? RetrievedAt）。一度も取れていなければ null。</param>
/// <param name="Source">残量の取得元（"PnP" / "GATT" 等）。不明なら null。</param>
public sealed record DeviceState(
    string DeviceId,
    string Name,
    int? BatteryPercent,
    ConnectionState Connection,
    DateTimeOffset? LastUpdated,
    string? Source);
