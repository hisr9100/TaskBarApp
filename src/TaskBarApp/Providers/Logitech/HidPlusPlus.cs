using System.Globalization;
using System.Text.RegularExpressions;

namespace TaskBarApp.Providers.Logitech;

/// <summary>HID++ 応答の種類。</summary>
internal enum HidppReplyKind
{
    /// <summary>この要求への応答ではない（他アプリの通信や通知など）。</summary>
    None = 0,

    /// <summary>この要求への正常応答。</summary>
    Match = 1,

    /// <summary>この要求へのエラー応答（HID++ 1.0 の 0x8F / 2.0 の 0xFF）。</summary>
    Error = 2,
}

/// <summary>
/// HID++ の要求組み立てと応答解析（I/O を持たない純粋関数）。
/// レポート形式: [ReportId, DeviceIndex, FeatureIndex(SubId), FunctionId&lt;&lt;4 | SoftwareId, Params...]。
/// </summary>
internal static partial class HidPlusPlus
{
    public const byte ShortReportId = 0x10;
    public const byte LongReportId = 0x11;
    public const int ShortReportLength = 7;
    public const int LongReportLength = 20;

    /// <summary>レシーバー自身、または USB / 有線で直結したデバイスを指すインデックス。</summary>
    public const byte DirectDeviceIndex = 0xFF;

    /// <summary>HID++ を話すコレクションのベンダー定義 Usage Page。</summary>
    public const ushort VendorUsagePage = 0xFF00;
    public const ushort ShortUsage = 0x0001;
    public const ushort LongUsage = 0x0002;

    public const ushort LogitechVendorId = 0x046D;

    // HID++ 2.0 の機能 ID。
    public const ushort FeatureRoot = 0x0000;
    public const ushort FeatureDeviceName = 0x0005;
    public const ushort FeatureBatteryLevelStatus = 0x1000;
    public const ushort FeatureUnifiedBattery = 0x1004;

    private const byte ErrorSubId10 = 0x8F;
    private const byte ErrorFeatureIndex20 = 0xFF;

    /// <summary>
    /// 要求レポートを組み立てる。<paramref name="reportLength"/> が 7 なら短形式 (0x10)、20 なら長形式 (0x11)。
    /// 収まらないパラメーターは切り捨てる。
    /// </summary>
    public static byte[] BuildRequest(int reportLength, byte deviceIndex, byte featureIndex, byte function, byte softwareId, ReadOnlySpan<byte> parameters)
    {
        if (reportLength != ShortReportLength && reportLength != LongReportLength)
        {
            throw new ArgumentOutOfRangeException(nameof(reportLength), reportLength, "HID++ のレポート長は 7 または 20 です。");
        }

        var report = new byte[reportLength];
        report[0] = reportLength == ShortReportLength ? ShortReportId : LongReportId;
        report[1] = deviceIndex;
        report[2] = featureIndex;
        report[3] = FunctionByte(function, softwareId);
        int count = Math.Min(parameters.Length, reportLength - 4);
        parameters[..count].CopyTo(report.AsSpan(4));
        return report;
    }

    /// <summary>関数 ID（上位 4 ビット）とソフトウェア ID（下位 4 ビット）を 1 バイトにまとめる。</summary>
    public static byte FunctionByte(byte function, byte softwareId) => (byte)(((function & 0x0F) << 4) | (softwareId & 0x0F));

    /// <summary>
    /// 受信レポートが指定した要求への応答かを判定する。
    /// エラー応答なら <paramref name="errorCode"/> にエラーコードを入れる。
    /// </summary>
    public static HidppReplyKind ClassifyReply(ReadOnlySpan<byte> report, byte deviceIndex, byte featureIndex, byte function, byte softwareId, out byte errorCode)
    {
        errorCode = 0;
        if (report.Length < 5
            || (report[0] != ShortReportId && report[0] != LongReportId)
            || report[1] != deviceIndex)
        {
            return HidppReplyKind.None;
        }

        byte fn = FunctionByte(function, softwareId);

        if (report[2] == featureIndex && report[3] == fn)
        {
            return HidppReplyKind.Match;
        }

        if ((report[2] == ErrorSubId10 || report[2] == ErrorFeatureIndex20)
            && report[3] == featureIndex
            && report[4] == fn)
        {
            errorCode = report.Length > 5 ? report[5] : (byte)0;
            return HidppReplyKind.Error;
        }

        return HidppReplyKind.None;
    }

    /// <summary>応答レポートのパラメーター部分（先頭 4 バイトを除いたもの）。</summary>
    public static byte[] GetParameters(ReadOnlySpan<byte> report) => report.Length > 4 ? report[4..].ToArray() : Array.Empty<byte>();

    /// <summary>
    /// Unified Battery (0x1004) GetStatus の応答から残量 % を求める。
    /// status: [0]=残量 %, [1]=レベルフラグ (1=危険, 2=低, 4=良好, 8=満充電), [2]=充電状態, [3]=外部電源。
    /// capabilities（GetCapabilities の応答、無ければ null）: [1] の bit1 が % 対応。
    /// % 非対応の機種はレベルフラグからおおよその値にする。取れなければ null。
    /// </summary>
    public static int? ParseUnifiedBatteryPercent(ReadOnlySpan<byte> status, ReadOnlySpan<byte> capabilities)
    {
        if (status.Length < 2)
        {
            return null;
        }

        int percent = status[0];
        bool supportsPercent = capabilities.Length < 2 || (capabilities[1] & 0x02) != 0;

        if (percent is > 0 and <= 100)
        {
            return percent;
        }

        if (percent == 0 && supportsPercent && status[1] != 0)
        {
            return 0;
        }

        return ApproximateFromLevel(status[1]);
    }

    /// <summary>レベルフラグからのおおよその残量 %（独自の目安）。フラグが無ければ null。</summary>
    internal static int? ApproximateFromLevel(byte levelFlags)
    {
        if ((levelFlags & 0x08) != 0)
        {
            return 100;
        }

        if ((levelFlags & 0x04) != 0)
        {
            return 50;
        }

        if ((levelFlags & 0x02) != 0)
        {
            return 20;
        }

        if ((levelFlags & 0x01) != 0)
        {
            return 5;
        }

        return null;
    }

    /// <summary>
    /// Battery Level Status (0x1000) GetBatteryLevelStatus の応答から残量 % を求める。
    /// [0]=現在の残量 %（0 は不明扱い）。取れなければ null。
    /// </summary>
    public static int? ParseBatteryLevelStatusPercent(ReadOnlySpan<byte> status)
    {
        if (status.Length < 1)
        {
            return null;
        }

        int percent = status[0];
        return percent is > 0 and <= 100 ? percent : null;
    }

    /// <summary>
    /// HID のデバイスインターフェイスパスを解析する。Logitech (VID 046D) の USB HID なら true。
    /// <paramref name="groupKey"/> は同じ物理インターフェイスの短形式・長形式コレクションで共通になるキー。
    /// </summary>
    public static bool TryParseInterfacePath(string? path, out ushort productId, out string groupKey)
    {
        productId = 0;
        groupKey = string.Empty;
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        Match m = InterfacePathRegex().Match(path);
        if (!m.Success)
        {
            return false;
        }

        productId = ushort.Parse(m.Groups["pid"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        string mi = m.Groups["mi"].Success ? m.Groups["mi"].Value : "--";

        // インスタンス ID の最後の要素はコレクションごとに異なる（例 7&3a4becd3&0&0000 / …&0001）。
        string instance = m.Groups["inst"].Value;
        int lastAmp = instance.LastIndexOf('&');
        string instancePrefix = lastAmp > 0 ? instance[..lastAmp] : instance;

        groupKey = string.Create(CultureInfo.InvariantCulture, $"{productId:X4}|{mi.ToUpperInvariant()}|{instancePrefix.ToUpperInvariant()}");
        return true;
    }

    /// <summary>表示・設定用のデバイス ID。BT アドレス（12 桁 hex）と衝突しない形にする。</summary>
    public static string MakeDeviceId(ushort productId, byte deviceIndex)
        => string.Create(CultureInfo.InvariantCulture, $"LOGI-{productId:X4}-{deviceIndex:X2}");

    [GeneratedRegex(@"hid#vid_046d&pid_(?<pid>[0-9a-f]{4})(&mi_(?<mi>[0-9a-f]{2}))?(&col[0-9a-f]{2})?#(?<inst>[^#]+)#", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InterfacePathRegex();
}
