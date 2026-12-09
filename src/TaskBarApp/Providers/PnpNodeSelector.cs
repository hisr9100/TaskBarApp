namespace TaskBarApp.Providers;

/// <summary>
/// 残量プロパティを探す PnP ノードの候補を、見つかりやすい順に並べる。
/// </summary>
public static class PnpNodeSelector
{
    private static readonly string[] PriorityPrefixes =
    {
        @"BTHENUM\{0000111E-0000-1000-8000-00805F9B34FB}", // 0: Handsfree（HFP の HF 側。イヤホン本体）
        @"BTHENUM\{0000111F-",                             // 1: Handsfree Audio Gateway（HFP の AG 側）
        @"BTHENUM\{",                                      // 2: その他クラシック BT サービス
        @"BTHENUM\DEV_",                                   // 3: クラシック BT 本体
        @"BTHLEDEVICE\{0000180F-",                         // 4: BLE Battery Service
        @"BTHLE\DEV_",                                     // 5: BLE 本体
    };

    /// <summary>
    /// アドレスを含むインスタンス ID だけに絞り、優先順（同順位内は OrdinalIgnoreCase 昇順）で返す。
    /// </summary>
    public static IReadOnlyList<string> OrderCandidates(IEnumerable<string> instanceIds, string address)
    {
        ArgumentNullException.ThrowIfNull(instanceIds);

        return instanceIds
            .Where(id => !string.IsNullOrEmpty(id) && BluetoothAddress.InstanceIdContains(id, address))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(GetPriority)
            .ThenBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    internal static int GetPriority(string instanceId)
    {
        for (int i = 0; i < PriorityPrefixes.Length; i++)
        {
            if (instanceId.StartsWith(PriorityPrefixes[i], StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return PriorityPrefixes.Length;
    }
}
