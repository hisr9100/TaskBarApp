using System.Runtime.InteropServices;

namespace TaskBarApp.Providers;

/// <summary>CfgMgr32.dll の P/Invoke と薄いラッパー。</summary>
internal static class CfgMgrNative
{
    internal const uint CR_SUCCESS = 0x00;
    internal const uint CR_NO_SUCH_DEVNODE = 0x0D;
    internal const uint CR_BUFFER_SMALL = 0x1A;
    internal const uint CR_NO_SUCH_VALUE = 0x25;

    internal const uint CM_LOCATE_DEVNODE_NORMAL = 0x0;
    internal const uint CM_GETIDLIST_FILTER_NONE = 0x0;
    internal const uint CM_GETIDLIST_FILTER_ENUMERATOR = 0x1;

    internal const uint DEVPROP_TYPE_SBYTE = 0x02;
    internal const uint DEVPROP_TYPE_BYTE = 0x03;
    internal const uint DEVPROP_TYPE_UINT16 = 0x05;
    internal const uint DEVPROP_TYPE_UINT32 = 0x07;
    internal const uint DEVPROP_TYPE_FILETIME = 0x10;
    internal const uint DEVPROP_TYPE_BOOLEAN = 0x11;

    private const int MaxRetries = 3;

    [StructLayout(LayoutKind.Sequential)]
    internal struct DEVPROPKEY
    {
        public Guid fmtid;
        public uint pid;

        public DEVPROPKEY(Guid fmtid, uint pid)
        {
            this.fmtid = fmtid;
            this.pid = pid;
        }

        public override readonly string ToString() => $"{{{fmtid.ToString().ToUpperInvariant()}}} {pid}";
    }

    [DllImport("CfgMgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern uint CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, uint ulFlags);

    [DllImport("CfgMgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern uint CM_Get_DevNode_PropertyW(
        uint dnDevInst,
        ref DEVPROPKEY propertyKey,
        out uint propertyType,
        byte[]? propertyBuffer,
        ref uint propertyBufferSize,
        uint ulFlags);

    [DllImport("CfgMgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern uint CM_Get_Device_ID_List_SizeW(out uint pulLen, string? pszFilter, uint ulFlags);

    [DllImport("CfgMgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern uint CM_Get_Device_ID_ListW(string? pszFilter, [Out] char[] buffer, uint bufferLen, uint ulFlags);

    /// <summary>
    /// 列挙子（"BTHENUM" 等）配下のインスタンス ID を返す。列挙子フィルタで取れない場合は
    /// 全デバイスを取得して「列挙子\」前方一致で絞る。失敗時は空。
    /// </summary>
    internal static IReadOnlyList<string> GetDeviceIds(string enumerator)
    {
        IReadOnlyList<string>? ids = GetDeviceIdList(enumerator, CM_GETIDLIST_FILTER_ENUMERATOR, out _);
        if (ids is not null)
        {
            return ids;
        }

        IReadOnlyList<string>? all = GetDeviceIdList(null, CM_GETIDLIST_FILTER_NONE, out _);
        if (all is null)
        {
            return Array.Empty<string>();
        }

        string prefix = enumerator + "\\";
        return all.Where(id => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>デバイス ID リストを取得する。失敗時は null と CR コード。</summary>
    internal static IReadOnlyList<string>? GetDeviceIdList(string? filter, uint flags, out uint cr)
    {
        cr = CR_SUCCESS;
        for (int attempt = 0; attempt < MaxRetries; attempt++)
        {
            cr = CM_Get_Device_ID_List_SizeW(out uint length, filter, flags);
            if (cr != CR_SUCCESS)
            {
                return null;
            }

            if (length == 0)
            {
                return Array.Empty<string>();
            }

            var buffer = new char[length];
            cr = CM_Get_Device_ID_ListW(filter, buffer, length, flags);
            if (cr == CR_BUFFER_SMALL)
            {
                // 取得の間にデバイスが増えた。サイズから取り直す。
                continue;
            }

            if (cr != CR_SUCCESS)
            {
                return null;
            }

            return SplitMultiSz(buffer);
        }

        return null;
    }

    internal static IReadOnlyList<string> SplitMultiSz(char[] buffer)
    {
        var result = new List<string>();
        int start = 0;
        for (int i = 0; i < buffer.Length; i++)
        {
            if (buffer[i] != '\0')
            {
                continue;
            }

            if (i == start)
            {
                // 連続 NUL = リスト終端。
                break;
            }

            result.Add(new string(buffer, start, i - start));
            start = i + 1;
        }

        return result;
    }

    /// <summary>インスタンス ID から DEVINST を得る（存在しない・非アクティブなら null）。</summary>
    internal static uint? Locate(string instanceId) => Locate(instanceId, out _);

    internal static uint? Locate(string instanceId, out uint cr)
    {
        cr = CM_Locate_DevNodeW(out uint devInst, instanceId, CM_LOCATE_DEVNODE_NORMAL);
        return cr == CR_SUCCESS ? devInst : null;
    }

    /// <summary>
    /// DevNode のプロパティを読む。サイズ問い合わせ → CR_BUFFER_SMALL → 確保し直して取得。
    /// </summary>
    internal static bool TryGetProperty(uint devInst, DEVPROPKEY key, out uint type, out byte[] data, out uint cr)
    {
        type = 0;
        data = Array.Empty<byte>();
        uint size = 0;

        for (int attempt = 0; attempt < MaxRetries; attempt++)
        {
            byte[]? buffer = size == 0 ? null : new byte[size];
            uint requested = size;
            cr = CM_Get_DevNode_PropertyW(devInst, ref key, out type, buffer, ref requested, 0);
            if (cr == CR_SUCCESS)
            {
                data = buffer is null ? Array.Empty<byte>() : (requested < buffer.Length ? buffer[..(int)requested] : buffer);
                return true;
            }

            if (cr != CR_BUFFER_SMALL || requested == 0)
            {
                return false;
            }

            size = requested;
        }

        cr = CR_BUFFER_SMALL;
        return false;
    }
}
