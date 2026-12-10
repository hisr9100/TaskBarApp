using TaskBarApp.Models;
using TaskBarApp.Settings;

namespace TaskBarApp.Core;

/// <summary>設定ウィンドウでの表示対象選択の計算結果。</summary>
/// <param name="TargetDevices">保存する表示対象。</param>
/// <param name="ShowNoDevices">何も表示しないか。</param>
public sealed record TargetSelectionResult(List<string> TargetDevices, bool ShowNoDevices);

/// <summary>設定ウィンドウでの表示対象選択に関する純粋ロジック。</summary>
public static class TargetSelection
{
    /// <summary>ShowNoDevices が false かつ TargetDevices が null/空/空白要素のみなら true（全表示）。</summary>
    public static bool IsShowAll(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.ShowNoDevices)
        {
            return false;
        }

        return settings.TargetDevices is null || settings.TargetDevices.All(string.IsNullOrWhiteSpace);
    }

    /// <summary>
    /// 設定ウィンドウを開いた時点でのチェック状態。
    /// 全表示なら true、何も表示しないなら false、それ以外は TargetDevices のいずれかに一致すれば true。
    /// </summary>
    public static bool IsInitiallyChecked(DeviceState device, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(settings);

        if (IsShowAll(settings))
        {
            return true;
        }

        if (settings.ShowNoDevices)
        {
            return false;
        }

        return settings.TargetDevices.Any(t => t is not null && DeviceFilter.Matches(device, t));
    }

    /// <summary>空白を除いた targets のうち、knownDevices のどれにも一致しないもの（元の順・Trim 済み）。</summary>
    public static IReadOnlyList<string> GetUnmatchedTargets(IReadOnlyList<string>? targets, IReadOnlyList<DeviceState> knownDevices)
    {
        ArgumentNullException.ThrowIfNull(knownDevices);

        if (targets is null)
        {
            return Array.Empty<string>();
        }

        return targets
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim())
            .Where(t => !knownDevices.Any(d => d is not null && DeviceFilter.Matches(d, t)))
            .ToList();
    }

    /// <summary>DeviceId が 12 桁 hex に正規化できれば "00:11:22:AA:BB:CC" 形式、できなければ DeviceId そのまま。</summary>
    public static string FormatAddress(string deviceId)
    {
        string? normalized = DeviceFilter.TryNormalizeAddress(deviceId);
        if (normalized is null)
        {
            return deviceId;
        }

        return string.Join(":", Enumerable.Range(0, 6).Select(i => normalized.Substring(i * 2, 2)));
    }

    /// <summary>
    /// 設定ウィンドウのチェック状態から保存する表示対象を計算する。
    /// 既存の指定は、一覧に出ない端末向け、または一致端末がすべてチェック済みなら残し、
    /// 一致端末の一部でもチェックが外れていれば捨てる。残した指定で拾えないチェック済み端末はアドレスで末尾に追加する。
    /// 「すべて表示」でなく、一覧の端末が 1 台もチェックされていない（一覧が空の場合を含む）ときは ShowNoDevices = true とし、
    /// TargetDevices には一覧に出ない既存指定だけを残す（データは失わず、表示は何もしない）。
    /// 1 台以上チェックがあれば ShowNoDevices = false。
    /// </summary>
    /// <param name="currentTargets">現在の TargetDevices。</param>
    /// <param name="knownDevices">一覧に出している端末。</param>
    /// <param name="checkedDeviceIds">チェック済み端末の DeviceId（大小無視で比較）。</param>
    /// <param name="showAll">「すべて表示」が選ばれているか。</param>
    public static TargetSelectionResult Compute(
        IReadOnlyList<string>? currentTargets,
        IReadOnlyList<DeviceState> knownDevices,
        IReadOnlyCollection<string> checkedDeviceIds,   // DeviceId。OrdinalIgnoreCase で比較
        bool showAll)
    {
        ArgumentNullException.ThrowIfNull(knownDevices);
        ArgumentNullException.ThrowIfNull(checkedDeviceIds);

        if (showAll)
        {
            return new TargetSelectionResult(new List<string>(), false);
        }

        List<DeviceState> known = knownDevices.Where(d => d is not null).ToList();
        var checkedIds = new HashSet<string>(checkedDeviceIds.Where(id => id is not null), StringComparer.OrdinalIgnoreCase);

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (currentTargets is not null)
        {
            foreach (string? target in currentTargets)
            {
                if (string.IsNullOrWhiteSpace(target))
                {
                    continue;
                }

                string trimmed = target.Trim();
                if (!seen.Add(trimmed))
                {
                    continue;
                }

                List<DeviceState> matched = known.Where(d => DeviceFilter.Matches(d, trimmed)).ToList();
                if (matched.Count == 0 || matched.All(d => checkedIds.Contains(d.DeviceId)))
                {
                    result.Add(trimmed);
                }
            }
        }

        foreach (DeviceState device in known)
        {
            if (!checkedIds.Contains(device.DeviceId))
            {
                continue;
            }

            if (result.Any(t => DeviceFilter.Matches(device, t)))
            {
                continue;
            }

            result.Add(FormatAddress(device.DeviceId));
        }

        // 一覧の端末が 1 台もチェックされていなければ何も表示しない（一覧に出ない指定は result に保持したまま）。
        bool anyChecked = known.Any(d => checkedIds.Contains(d.DeviceId));
        if (!anyChecked)
        {
            return new TargetSelectionResult(result, true);
        }

        return new TargetSelectionResult(result, false);
    }
}
