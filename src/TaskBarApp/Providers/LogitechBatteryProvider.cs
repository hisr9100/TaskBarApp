using System.Globalization;
using System.Text;
using TaskBarApp.Diagnostics;
using TaskBarApp.Models;
using TaskBarApp.Providers.Logitech;

namespace TaskBarApp.Providers;

/// <summary>
/// Logitech (Logicool) のワイヤレスデバイスの残量を HID++ 2.0 で直接読む。
/// LIGHTSPEED / Unifying レシーバー経由（デバイスインデックス 1〜6）と、USB 直結（0xFF）に対応する。
/// 残量は Unified Battery (0x1004)、無ければ Battery Level Status (0x1000) から取る。
/// G HUB 等の常駐ソフトは不要（動いていても共存する）。
/// </summary>
public sealed class LogitechBatteryProvider : ILogitechBatteryProvider, IDiagnosticSource
{
    private const string SourceName = "Logitech";
    private const byte MaxReceiverDeviceIndex = 6;

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(1);

    private readonly object _lock = new();
    private readonly Dictionary<string, string> _knownDevices = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<string> _diagnosticLines = Array.Empty<string>();

    public string Name => SourceName;

    public IReadOnlyList<string> GetDiagnosticLines()
    {
        lock (_lock)
        {
            return _diagnosticLines;
        }
    }

    public async Task<IReadOnlyList<BatteryReading>> GetBatteryLevelsAsync(CancellationToken cancellationToken)
    {
        var diag = new List<string>();
        var readings = new List<BatteryReading>();
        try
        {
            IReadOnlyList<InterfaceGroup> groups = await Task.Run(() => FindInterfaces(diag), cancellationToken).ConfigureAwait(false);

            foreach (InterfaceGroup group in groups)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    await ReadGroupAsync(group, readings, diag, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    diag.Add($"Logitech: PID {group.ProductId:X4}: failed: {ex.GetType().Name}: {ex.Message}");
                    AppLog.Warn($"LogitechBatteryProvider: PID {group.ProductId:X4} の読み取りに失敗しました。", ex);
                }
            }

            AddMissingKnownDevices(readings);
            return readings;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            diag.Add($"Logitech: failed: {ex.GetType().Name}: {ex.Message}");
            AppLog.Error("LogitechBatteryProvider: 残量の取得に失敗しました。", ex);
            return readings;
        }
        finally
        {
            lock (_lock)
            {
                _diagnosticLines = diag;
            }
        }
    }

    /// <summary>このセッションで一度見つかったのに今回応答しなかったデバイスは未接続として返す。</summary>
    private void AddMissingKnownDevices(List<BatteryReading> readings)
    {
        var seen = new HashSet<string>(readings.Select(r => r.DeviceId), StringComparer.OrdinalIgnoreCase);
        DateTimeOffset now = DateTimeOffset.Now;
        lock (_lock)
        {
            foreach ((string id, string name) in _knownDevices)
            {
                if (!seen.Contains(id))
                {
                    readings.Add(new BatteryReading(id, name, null, ConnectionState.Disconnected, now, SourceName));
                }
            }
        }
    }

    private static IReadOnlyList<InterfaceGroup> FindInterfaces(List<string> diag)
    {
        var groups = new Dictionary<string, InterfaceGroup>(StringComparer.Ordinal);

        foreach (string path in HidNative.GetHidInterfacePaths())
        {
            if (!HidPlusPlus.TryParseInterfacePath(path, out ushort pid, out string key))
            {
                continue;
            }

            HidNative.HidCollectionInfo? info = HidNative.TryGetCollectionInfo(path);
            if (info is not { UsagePage: HidPlusPlus.VendorUsagePage } caps
                || (caps.Usage != HidPlusPlus.ShortUsage && caps.Usage != HidPlusPlus.LongUsage))
            {
                continue;
            }

            if (!groups.TryGetValue(key, out InterfaceGroup? group))
            {
                group = new InterfaceGroup(pid);
                groups.Add(key, group);
            }

            if (caps.Usage == HidPlusPlus.ShortUsage)
            {
                group.ShortPath = path;
                group.ShortInputLength = caps.InputReportLength;
            }
            else
            {
                group.LongPath = path;
                group.LongInputLength = caps.InputReportLength;
            }
        }

        diag.Add($"Logitech: HID++ interfaces: {groups.Count}");
        foreach (InterfaceGroup g in groups.Values)
        {
            diag.Add($"Logitech:   PID {g.ProductId:X4} short={(g.ShortPath is null ? "no" : "yes")} long={(g.LongPath is null ? "no" : "yes")}");
        }

        return groups.Values.ToList();
    }

    private async Task ReadGroupAsync(InterfaceGroup group, List<BatteryReading> readings, List<string> diag, CancellationToken token)
    {
        FileStream? shortStream = null;
        FileStream? longStream = null;
        try
        {
            if (group.ShortPath is not null)
            {
                shortStream = HidNative.TryOpenReadWrite(group.ShortPath, out int err);
                if (shortStream is null)
                {
                    diag.Add($"Logitech: PID {group.ProductId:X4}: short open failed (Win32 {err})");
                }
            }

            if (group.LongPath is not null)
            {
                longStream = HidNative.TryOpenReadWrite(group.LongPath, out int err);
                if (longStream is null)
                {
                    diag.Add($"Logitech: PID {group.ProductId:X4}: long open failed (Win32 {err})");
                }
            }
        }
        catch
        {
            shortStream?.Dispose();
            longStream?.Dispose();
            throw;
        }

        if (shortStream is null && longStream is null)
        {
            return;
        }

        using var channel = new HidPlusPlusChannel(shortStream, group.ShortInputLength, longStream, group.LongInputLength);

        // USB 直結のデバイス自身なら 0xFF で HID++ 2.0 が応答する。レシーバーは HID++ 1.0 なのでエラーになる。
        BatteryReading? direct = await TryReadDeviceAsync(channel, group.ProductId, HidPlusPlus.DirectDeviceIndex, diag, token).ConfigureAwait(false);
        if (direct is not null)
        {
            readings.Add(direct);
            return;
        }

        for (byte index = 1; index <= MaxReceiverDeviceIndex; index++)
        {
            BatteryReading? reading = await TryReadDeviceAsync(channel, group.ProductId, index, diag, token).ConfigureAwait(false);
            if (reading is not null)
            {
                readings.Add(reading);
            }
        }
    }

    private async Task<BatteryReading?> TryReadDeviceAsync(HidPlusPlusChannel channel, ushort productId, byte index, List<string> diag, CancellationToken token)
    {
        string prefix = string.Create(CultureInfo.InvariantCulture, $"Logitech: PID {productId:X4} #{index:X2}:");

        // Root (0x0000) 関数 1 = GetProtocolVersion。HID++ 2.0 以上のデバイスだけが応答する。
        HidppResult ping = await channel.RequestAsync(index, 0x00, 1, ReadOnlyMemory<byte>.Empty, RequestTimeout, token).ConfigureAwait(false);
        if (!ping.IsSuccess || ping.Parameters.Length < 1 || ping.Parameters[0] < 2)
        {
            diag.Add($"{prefix} no HID++ 2.0 device ({Describe(ping)})");
            return null;
        }

        string deviceId = HidPlusPlus.MakeDeviceId(productId, index);
        string name = await ReadNameAsync(channel, index, token).ConfigureAwait(false)
            ?? string.Create(CultureInfo.InvariantCulture, $"Logitech デバイス {index}");

        int? percent = null;
        string method = "none";

        byte? unified = await GetFeatureIndexAsync(channel, index, HidPlusPlus.FeatureUnifiedBattery, token).ConfigureAwait(false);
        if (unified is byte u)
        {
            HidppResult caps = await channel.RequestAsync(index, u, 0, ReadOnlyMemory<byte>.Empty, RequestTimeout, token).ConfigureAwait(false);
            HidppResult status = await channel.RequestAsync(index, u, 1, ReadOnlyMemory<byte>.Empty, RequestTimeout, token).ConfigureAwait(false);
            if (status.IsSuccess)
            {
                percent = HidPlusPlus.ParseUnifiedBatteryPercent(status.Parameters, caps.IsSuccess ? caps.Parameters : ReadOnlySpan<byte>.Empty);
                method = $"0x1004 status={Hex(status.Parameters, 4)} caps={(caps.IsSuccess ? Hex(caps.Parameters, 2) : Describe(caps))}";
            }
            else
            {
                method = $"0x1004 {Describe(status)}";
            }
        }
        else
        {
            byte? level = await GetFeatureIndexAsync(channel, index, HidPlusPlus.FeatureBatteryLevelStatus, token).ConfigureAwait(false);
            if (level is byte l)
            {
                HidppResult status = await channel.RequestAsync(index, l, 0, ReadOnlyMemory<byte>.Empty, RequestTimeout, token).ConfigureAwait(false);
                percent = status.IsSuccess ? HidPlusPlus.ParseBatteryLevelStatusPercent(status.Parameters) : null;
                method = status.IsSuccess ? $"0x1000 status={Hex(status.Parameters, 3)}" : $"0x1000 {Describe(status)}";
            }
        }

        diag.Add($"{prefix} id={deviceId} name=\"{name}\" protocol={ping.Parameters[0]}.{(ping.Parameters.Length > 1 ? ping.Parameters[1] : 0)} battery={(percent?.ToString(CultureInfo.InvariantCulture) ?? "null")} ({method})");

        lock (_lock)
        {
            _knownDevices[deviceId] = name;
        }

        return new BatteryReading(deviceId, name, percent, ConnectionState.Connected, DateTimeOffset.Now, SourceName);
    }

    /// <summary>Root GetFeature で機能 ID のインデックスを引く。無ければ null。</summary>
    private static async Task<byte?> GetFeatureIndexAsync(HidPlusPlusChannel channel, byte index, ushort featureId, CancellationToken token)
    {
        byte[] param = { (byte)(featureId >> 8), (byte)featureId };
        HidppResult result = await channel.RequestAsync(index, 0x00, 0, param, RequestTimeout, token).ConfigureAwait(false);
        if (!result.IsSuccess || result.Parameters.Length < 1 || result.Parameters[0] == 0)
        {
            return null;
        }

        return result.Parameters[0];
    }

    /// <summary>Device Name (0x0005) から名前を読む。読めなければ null。</summary>
    private static async Task<string?> ReadNameAsync(HidPlusPlusChannel channel, byte index, CancellationToken token)
    {
        byte? feature = await GetFeatureIndexAsync(channel, index, HidPlusPlus.FeatureDeviceName, token).ConfigureAwait(false);
        if (feature is not byte f)
        {
            return null;
        }

        HidppResult count = await channel.RequestAsync(index, f, 0, ReadOnlyMemory<byte>.Empty, RequestTimeout, token).ConfigureAwait(false);
        if (!count.IsSuccess || count.Parameters.Length < 1 || count.Parameters[0] == 0)
        {
            return null;
        }

        int length = Math.Min((int)count.Parameters[0], 64);
        var bytes = new List<byte>(length);
        while (bytes.Count < length)
        {
            HidppResult part = await channel.RequestAsync(index, f, 1, new[] { (byte)bytes.Count }, RequestTimeout, token).ConfigureAwait(false);
            if (!part.IsSuccess || part.Parameters.Length == 0)
            {
                break;
            }

            bytes.AddRange(part.Parameters.Take(length - bytes.Count));
        }

        string name = Encoding.UTF8.GetString(bytes.ToArray()).TrimEnd('\0').Trim();
        return name.Length > 0 ? name : null;
    }

    private static string Describe(HidppResult result) => result.Kind switch
    {
        HidppReplyKind.Match => "ok",
        HidppReplyKind.Error => string.Create(CultureInfo.InvariantCulture, $"error 0x{result.ErrorCode:X2}"),
        _ => "timeout",
    };

    private static string Hex(byte[] data, int count) => Convert.ToHexString(data.AsSpan(0, Math.Min(count, data.Length)));

    private sealed class InterfaceGroup(ushort productId)
    {
        public ushort ProductId { get; } = productId;

        public string? ShortPath { get; set; }

        public int ShortInputLength { get; set; }

        public string? LongPath { get; set; }

        public int LongInputLength { get; set; }
    }
}
