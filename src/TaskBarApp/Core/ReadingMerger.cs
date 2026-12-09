using TaskBarApp.Models;

namespace TaskBarApp.Core;

/// <summary>複数プロバイダーの読み取り結果をまとめ、表示用状態へ反映する。</summary>
public static class ReadingMerger
{
    /// <summary>
    /// プロバイダー優先順に並んだ読み取り結果を DeviceId 単位（大小無視）でまとめる。
    /// 結果はデバイスの初出順。
    /// </summary>
    public static IReadOnlyList<BatteryReading> Merge(IEnumerable<BatteryReading> readingsInProviderPriorityOrder)
    {
        ArgumentNullException.ThrowIfNull(readingsInProviderPriorityOrder);

        var order = new List<string>();
        var groups = new Dictionary<string, List<BatteryReading>>(StringComparer.OrdinalIgnoreCase);

        foreach (BatteryReading reading in readingsInProviderPriorityOrder)
        {
            if (reading is null || string.IsNullOrEmpty(reading.DeviceId))
            {
                continue;
            }

            if (!groups.TryGetValue(reading.DeviceId, out List<BatteryReading>? list))
            {
                list = new List<BatteryReading>();
                groups.Add(reading.DeviceId, list);
                order.Add(reading.DeviceId);
            }

            list.Add(reading);
        }

        var result = new List<BatteryReading>(order.Count);
        foreach (string id in order)
        {
            result.Add(MergeGroup(groups[id]));
        }

        return result;
    }

    /// <summary>まとめた読み取り結果を前回状態に反映した新しい状態を返す。</summary>
    public static DeviceState Apply(DeviceState? previous, BatteryReading merged, ConnectionState? watcherConnection)
    {
        ArgumentNullException.ThrowIfNull(merged);

        // 監視値を優先。監視値がなく取得結果も不明なら、前回の既知の接続状態を引き継ぐ。
        ConnectionState connection = watcherConnection
            ?? (merged.Connection != ConnectionState.Unknown
                ? merged.Connection
                : previous?.Connection ?? ConnectionState.Unknown);

        string name = !string.IsNullOrWhiteSpace(merged.Name)
            ? merged.Name
            : !string.IsNullOrWhiteSpace(previous?.Name) ? previous!.Name : merged.DeviceId;

        if (merged.BatteryPercent is int percent)
        {
            return new DeviceState(
                merged.DeviceId,
                name,
                percent,
                connection,
                merged.SourceTimestamp ?? merged.RetrievedAt,
                merged.Source);
        }

        // 残量が取れなかった場合は古い値を表示しない（null）。最終取得時刻と取得元は引き継ぐ。
        return new DeviceState(
            merged.DeviceId,
            name,
            null,
            connection,
            previous?.LastUpdated,
            previous?.Source);
    }

    private static BatteryReading MergeGroup(List<BatteryReading> readings)
    {
        BatteryReading first = readings[0];
        BatteryReading primary = readings.FirstOrDefault(r => r.BatteryPercent is not null) ?? first;

        string name = readings.Select(r => r.Name).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
            ?? first.DeviceId;

        ConnectionState connection =
            readings.Any(r => r.Connection == ConnectionState.Connected) ? ConnectionState.Connected
            : readings.Any(r => r.Connection == ConnectionState.Disconnected) ? ConnectionState.Disconnected
            : ConnectionState.Unknown;

        return primary with
        {
            DeviceId = first.DeviceId,
            Name = name,
            Connection = connection,
        };
    }
}
