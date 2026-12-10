using System.Reflection;
using System.Text;
using TaskBarApp.Diagnostics;

namespace TaskBarApp.UI;

/// <summary>
/// 通知領域アイコンの識別子（NOTIFYICONDATA.uID）を端末ごとに固定する。
/// Windows はアイコンを「exe のパス + uID」で見分け、タスクバーに出したまま（ピン留め）にする設定もこの組で覚える。
/// WinForms の NotifyIcon は作るたびに連番の uID を振るため、アプリの再起動や端末の再接続でアイコンを作り直すと
/// 別のアイコン扱いになり、ピン留めが外れて隠れた側（∧ の中）に戻ってしまう。
/// そこで端末 ID から決まる値を、表示（Visible = true）より前に NotifyIcon の内部フィールドへ設定する。
/// </summary>
internal static class TrayIconIdentity
{
    /// <summary>端末が 0 件のときに出すアプリアイコンの uID（従来の最初のアイコンと同じ 1 にして、既存のピン留めを引き継ぐ）。</summary>
    internal const uint PlaceholderId = 1;

    /// <summary>端末アイコンの uID の下限。WinForms が自動で振る小さい連番と重ならないようにする。</summary>
    internal const uint MinDeviceId = 0x1000;

    private const uint MaxDeviceId = 0x7FFFFFFF;

    private static readonly FieldInfo? IdField =
        typeof(NotifyIcon).GetField("_id", BindingFlags.Instance | BindingFlags.NonPublic) is { FieldType: var t } f && t == typeof(uint)
            ? f
            : null;

    private static bool s_warned;

    /// <summary>この実行環境で uID を固定できるか（WinForms の内部実装が想定どおりか）。</summary>
    internal static bool IsSupported => IdField is not null;

    /// <summary>キー（端末 ID）から決まる uID。同じキーなら常に同じ値（再起動しても変わらない）。</summary>
    internal static uint GetStableId(string key, string placeholderKey)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (string.Equals(key, placeholderKey, StringComparison.Ordinal))
        {
            return PlaceholderId;
        }

        // FNV-1a（32bit）。string.GetHashCode はプロセスごとに変わるので使わない。
        uint hash = 2166136261;
        foreach (byte b in Encoding.UTF8.GetBytes(key.ToUpperInvariant()))
        {
            hash ^= b;
            hash *= 16777619;
        }

        return MinDeviceId + (hash % (MaxDeviceId - MinDeviceId + 1));
    }

    /// <summary>使用中の uID と重ならない値を選ぶ（重なれば 1 ずつずらす。まず起きない）。</summary>
    internal static uint PickUnused(uint preferred, IReadOnlySet<uint> used)
    {
        ArgumentNullException.ThrowIfNull(used);
        uint id = preferred;
        while (used.Contains(id))
        {
            id = id >= MaxDeviceId ? MinDeviceId : id + 1;
        }

        return id;
    }

    /// <summary>NotifyIcon に設定されている uID（取得できなければ null）。</summary>
    internal static uint? GetId(NotifyIcon icon)
    {
        ArgumentNullException.ThrowIfNull(icon);
        return IdField?.GetValue(icon) is uint id ? id : null;
    }

    /// <summary>
    /// 表示前の NotifyIcon に uID を設定する。Visible = true より前に呼ぶこと。
    /// 設定できなければ（WinForms の実装変更など）ログに 1 回だけ残し、WinForms の連番のまま動かす。
    /// </summary>
    internal static bool TryAssign(NotifyIcon icon, uint id)
    {
        ArgumentNullException.ThrowIfNull(icon);
        if (IdField is null)
        {
            WarnOnce("NotifyIcon の内部フィールド _id が見つからないため、トレイアイコンの識別子を固定できません（ピン留めが再起動で外れることがあります）。", null);
            return false;
        }

        try
        {
            IdField.SetValue(icon, id);
            return true;
        }
        catch (Exception ex)
        {
            WarnOnce("トレイアイコンの識別子の固定に失敗しました（ピン留めが再起動で外れることがあります）。", ex);
            return false;
        }
    }

    private static void WarnOnce(string message, Exception? ex)
    {
        if (s_warned)
        {
            return;
        }

        s_warned = true;
        AppLog.Warn(message, ex);
    }
}
