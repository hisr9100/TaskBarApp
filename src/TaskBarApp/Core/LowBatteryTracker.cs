using System.Globalization;
using TaskBarApp.Models;

namespace TaskBarApp.Core;

/// <summary>
/// 低残量の通知済み端末を記録し、新たに通知すべき端末を判定する。UI スレッド専用（スレッドセーフではない）。
/// 残量がしきい値を上回ったのを観測したときだけ記録を外すので、切断や残量不明を挟んでも同じ低残量で通知を繰り返さない。
/// </summary>
internal sealed class LowBatteryTracker
{
    public const string Title = "バッテリー残量が少なくなっています";

    private readonly HashSet<string> _notified = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 今回新たに通知すべき端末（入力順）を返す。enabled が false なら常に空（回復による記録削除だけ行う）。
    /// 対象は残量があり未接続でない端末。残量 &lt;= threshold かつ未通知なら通知し記録、残量 &gt; threshold なら記録を外す。
    /// </summary>
    public IReadOnlyList<DeviceState> Update(IReadOnlyList<DeviceState> visible, int threshold, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(visible);

        var result = new List<DeviceState>();
        foreach (DeviceState state in visible)
        {
            if (state is null || state.BatteryPercent is not int pct || state.Connection == ConnectionState.Disconnected)
            {
                continue;
            }

            if (pct > threshold)
            {
                _notified.Remove(state.DeviceId);
                continue;
            }

            if (enabled && _notified.Add(state.DeviceId))
            {
                result.Add(state);
            }
        }

        return result;
    }

    /// <summary>"{Name} の残量が {pct}% です"。Name が空白なら DeviceId を使う。</summary>
    public static string FormatMessage(DeviceState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        string name = string.IsNullOrWhiteSpace(state.Name) ? state.DeviceId : state.Name;
        string pct = state.BatteryPercent is int p ? p.ToString(CultureInfo.InvariantCulture) : "?";
        return $"{name} の残量が {pct}% です";
    }
}
