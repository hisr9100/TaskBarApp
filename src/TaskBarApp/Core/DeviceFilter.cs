using TaskBarApp.Models;

namespace TaskBarApp.Core;

/// <summary>設定の表示対象に従ってデバイス状態を絞り込み・並べ替える。</summary>
public static class DeviceFilter
{
    /// <summary>
    /// target（BT アドレス・表示名・DeviceId のいずれか）が device に一致するか。
    /// アドレスは正規化して比較し、名前と DeviceId は大小無視の完全一致。target が空白なら false。
    /// </summary>
    public static bool Matches(DeviceState device, string target)
    {
        ArgumentNullException.ThrowIfNull(device);

        if (string.IsNullOrWhiteSpace(target))
        {
            return false;
        }

        string trimmed = target.Trim();
        string? address = TryNormalizeAddress(trimmed);

        return (address is not null && string.Equals(TryNormalizeAddress(device.DeviceId), address, StringComparison.Ordinal))
            || string.Equals(device.Name, trimmed, StringComparison.OrdinalIgnoreCase)
            || string.Equals(device.DeviceId, trimmed, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>トレイに表示できる状態か（残量があり、未接続でない）。接続状態が不明でも残量があれば表示する。</summary>
    public static bool IsDisplayable(DeviceState device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return device.BatteryPercent is not null && device.Connection != ConnectionState.Disconnected;
    }

    /// <summary>
    /// showNoDevices が true なら空を返す。
    /// 対象リストが null/空なら、このセッションで一度でも残量が取れたデバイスを名前順（大小無視）で返す。
    /// 指定があれば <see cref="Matches"/> で照合し、設定の並び順で返す。
    /// いずれも最後に <see cref="IsDisplayable"/> を満たすものだけに絞る。
    /// </summary>
    public static IReadOnlyList<DeviceState> Apply(IEnumerable<DeviceState> all, IReadOnlyList<string>? targetDevices, bool showNoDevices = false)
    {
        ArgumentNullException.ThrowIfNull(all);

        if (showNoDevices)
        {
            return Array.Empty<DeviceState>();
        }

        List<DeviceState> devices = all.Where(d => d is not null).ToList();

        if (targetDevices is null || targetDevices.Count == 0)
        {
            return devices
                .Where(d => d.LastUpdated is not null)
                .Where(IsDisplayable)
                .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(d => d.DeviceId, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        var result = new List<DeviceState>();
        var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string? target in targetDevices)
        {
            if (string.IsNullOrWhiteSpace(target))
            {
                continue;
            }

            IEnumerable<DeviceState> matches = devices
                .Where(d => Matches(d, target))
                .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(d => d.DeviceId, StringComparer.OrdinalIgnoreCase);

            foreach (DeviceState device in matches)
            {
                if (added.Add(device.DeviceId))
                {
                    result.Add(device);
                }
            }
        }

        return result.Where(IsDisplayable).ToList();
    }

    /// <summary>':' と '-' を除去して大文字化し、12 桁 hex なら返す。それ以外は null。</summary>
    internal static string? TryNormalizeAddress(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string normalized = value.Trim().Replace(":", string.Empty).Replace("-", string.Empty).ToUpperInvariant();
        if (normalized.Length != 12)
        {
            return null;
        }

        foreach (char c in normalized)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return null;
            }
        }

        return normalized;
    }
}
