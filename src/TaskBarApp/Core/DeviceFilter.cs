using TaskBarApp.Models;

namespace TaskBarApp.Core;

/// <summary>設定の表示対象に従ってデバイス状態を絞り込み・並べ替える。</summary>
public static class DeviceFilter
{
    /// <summary>
    /// 対象リストが空なら、このセッションで一度でも残量が取れたデバイスを名前順（大小無視）で返す。
    /// 指定があれば、アドレス（正規化して比較）または名前（大小無視の完全一致）で照合し、設定の並び順で返す。
    /// </summary>
    public static IReadOnlyList<DeviceState> Apply(IEnumerable<DeviceState> all, IReadOnlyList<string> targetDevices)
    {
        ArgumentNullException.ThrowIfNull(all);

        List<DeviceState> devices = all.Where(d => d is not null).ToList();

        if (targetDevices is null || targetDevices.Count == 0)
        {
            return devices
                .Where(d => d.LastUpdated is not null)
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

            string trimmed = target.Trim();
            string? address = TryNormalizeAddress(trimmed);

            IEnumerable<DeviceState> matches = devices
                .Where(d =>
                    (address is not null && string.Equals(TryNormalizeAddress(d.DeviceId), address, StringComparison.Ordinal))
                    || string.Equals(d.Name, trimmed, StringComparison.OrdinalIgnoreCase))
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

        return result;
    }

    /// <summary>':' と '-' を除去して大文字化し、12 桁 hex なら返す。それ以外は null。</summary>
    private static string? TryNormalizeAddress(string? value)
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
