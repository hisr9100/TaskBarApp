using System.Globalization;
using System.Text.RegularExpressions;
using TaskBarApp.Diagnostics;
using TaskBarApp.Models;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace TaskBarApp.Providers;

/// <summary>
/// PnP デバイスプロパティ（DEVPKEY {104EA319-6EE2-4701-BD47-8DDBF425BBE5} pid 2）から残量を読む。
/// Windows が HFP / BLE Battery Service 経由で取得してキャッシュしている値。
/// </summary>
public sealed class PnpBatteryProvider : IBatteryProvider, IDiagnosticSource
{
    private const string SourceName = "PnP";

    private static readonly Guid BatteryFmtid = new("104EA319-6EE2-4701-BD47-8DDBF425BBE5");
    private static readonly Guid ConnectedFmtid = new("83DA6326-97A6-4088-9453-A1923F573B29");

    private static readonly CfgMgrNative.DEVPROPKEY BatteryLevelKey = new(BatteryFmtid, 2);
    private static readonly CfgMgrNative.DEVPROPKEY BatteryTimestampKey = new(BatteryFmtid, 7);
    private static readonly CfgMgrNative.DEVPROPKEY IsConnectedKey = new(ConnectedFmtid, 15);

    private static readonly string[] Enumerators = { "BTHENUM", "BTHLE", "BTHLEDEVICE" };

    private readonly object _diagLock = new();
    private IReadOnlyList<string> _diagnosticLines = Array.Empty<string>();

    public string Name => SourceName;

    public IReadOnlyList<string> GetDiagnosticLines()
    {
        lock (_diagLock)
        {
            return _diagnosticLines;
        }
    }

    public async Task<IReadOnlyList<BatteryReading>> GetBatteryLevelsAsync(CancellationToken cancellationToken)
    {
        var diag = new List<string>();
        try
        {
            IReadOnlyList<PairedBluetoothDevice> devices = await PairedBluetoothDevice.FindAllAsync(diag, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            IReadOnlyList<BatteryReading> readings = await Task.Run(() => ReadAll(devices, diag, cancellationToken), cancellationToken).ConfigureAwait(false);
            return readings;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            diag.Add($"PnP: failed: {ex.GetType().Name}: {ex.Message}");
            AppLog.Error("PnpBatteryProvider: 残量の取得に失敗しました。", ex);
            return Array.Empty<BatteryReading>();
        }
        finally
        {
            lock (_diagLock)
            {
                _diagnosticLines = diag.ToArray();
            }
        }
    }

    private static IReadOnlyList<BatteryReading> ReadAll(IReadOnlyList<PairedBluetoothDevice> devices, List<string> diag, CancellationToken cancellationToken)
    {
        var instanceIds = new List<string>();
        foreach (string enumerator in Enumerators)
        {
            IReadOnlyList<string> ids = CfgMgrNative.GetDeviceIds(enumerator);
            diag.Add($"PnP: enumerator {enumerator}: {ids.Count} ids");
            instanceIds.AddRange(ids);
        }

        var results = new List<BatteryReading>(devices.Count);
        foreach (PairedBluetoothDevice device in devices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(ReadDevice(device, instanceIds, diag));
        }

        return results;
    }

    private static BatteryReading ReadDevice(PairedBluetoothDevice device, IReadOnlyList<string> instanceIds, List<string> diag)
    {
        int? percent = null;
        DateTimeOffset? sourceTimestamp = null;
        ConnectionState connection = device.IsConnected switch
        {
            true => ConnectionState.Connected,
            false => ConnectionState.Disconnected,
            null => ConnectionState.Unknown,
        };

        diag.Add($"PnP: device {device.Address} \"{device.Name}\" aepConnected={FormatBool(device.IsConnected)}");

        try
        {
            IReadOnlyList<string> candidates = PnpNodeSelector.OrderCandidates(instanceIds, device.Address);
            if (candidates.Count == 0)
            {
                diag.Add("  (no PnP nodes)");
            }

            foreach (string nodeId in candidates)
            {
                uint? devInst = CfgMgrNative.Locate(nodeId, out uint locateCr);
                if (devInst is null)
                {
                    diag.Add($"  node {nodeId}: locate cr=0x{locateCr:X2}");
                    continue;
                }

                bool ok = CfgMgrNative.TryGetProperty(devInst.Value, BatteryLevelKey, out uint type, out byte[] data, out uint cr);
                if (!ok)
                {
                    diag.Add($"  node {nodeId}: pid2 cr=0x{cr:X2}");
                    continue;
                }

                int? value = DecodeBatteryValue(type, data);
                diag.Add($"  node {nodeId}: pid2 cr=0x{cr:X2} type=0x{type:X2} len={data.Length} value={(value?.ToString(CultureInfo.InvariantCulture) ?? "invalid")}");
                if (value is null)
                {
                    continue;
                }

                percent = value;
                if (CfgMgrNative.TryGetProperty(devInst.Value, BatteryTimestampKey, out uint tsType, out byte[] tsData, out uint tsCr)
                    && tsType == CfgMgrNative.DEVPROP_TYPE_FILETIME
                    && tsData.Length == 8)
                {
                    try
                    {
                        sourceTimestamp = DateTimeOffset.FromFileTime(BitConverter.ToInt64(tsData, 0));
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                        sourceTimestamp = null;
                    }
                }

                diag.Add($"  -> adopted {nodeId}: {value}% pid7 cr=0x{tsCr:X2} type=0x{tsType:X2} ts={sourceTimestamp?.ToString("o", CultureInfo.InvariantCulture) ?? "-"}");
                break;
            }

            if (connection == ConnectionState.Unknown)
            {
                connection = ReadConnectionFromDevNode(candidates, diag);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            diag.Add($"  failed: {ex.GetType().Name}: {ex.Message}");
            AppLog.Warn($"PnpBatteryProvider: {device.Address} の読み取りに失敗しました。", ex);
        }

        return new BatteryReading(
            device.Address,
            string.IsNullOrWhiteSpace(device.Name) ? device.Address : device.Name,
            percent,
            connection,
            DateTimeOffset.Now,
            SourceName,
            sourceTimestamp);
    }

    private static ConnectionState ReadConnectionFromDevNode(IReadOnlyList<string> candidates, List<string> diag)
    {
        foreach (string nodeId in candidates)
        {
            if (!nodeId.StartsWith(@"BTHENUM\DEV_", StringComparison.OrdinalIgnoreCase)
                && !nodeId.StartsWith(@"BTHLE\DEV_", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            uint? devInst = CfgMgrNative.Locate(nodeId);
            if (devInst is null)
            {
                continue;
            }

            if (CfgMgrNative.TryGetProperty(devInst.Value, IsConnectedKey, out uint type, out byte[] data, out uint cr)
                && type == CfgMgrNative.DEVPROP_TYPE_BOOLEAN
                && data.Length >= 1)
            {
                bool connected = data[0] != 0;
                diag.Add($"  connection from {nodeId}: {connected}");
                return connected ? ConnectionState.Connected : ConnectionState.Disconnected;
            }

            diag.Add($"  connection from {nodeId}: cr=0x{cr:X2} type=0x{type:X2}");
        }

        return ConnectionState.Unknown;
    }

    /// <summary>pid 2 の生データを 0..100 の値に。無効なら null。</summary>
    internal static int? DecodeBatteryValue(uint type, byte[] data)
    {
        long value;
        switch (type)
        {
            case CfgMgrNative.DEVPROP_TYPE_BYTE when data.Length >= 1:
                value = data[0];
                break;
            case CfgMgrNative.DEVPROP_TYPE_SBYTE when data.Length >= 1:
                value = unchecked((sbyte)data[0]);
                break;
            case CfgMgrNative.DEVPROP_TYPE_UINT16 when data.Length >= 2:
                value = BitConverter.ToUInt16(data, 0);
                break;
            case CfgMgrNative.DEVPROP_TYPE_UINT32 when data.Length >= 4:
                value = BitConverter.ToUInt32(data, 0);
                break;
            default:
                return null;
        }

        return value is >= 0 and <= 100 ? (int)value : null;
    }

    private static string FormatBool(bool? value) => value switch
    {
        true => "true",
        false => "false",
        null => "unknown",
    };
}

/// <summary>ペアリング済み BT デバイス（AEP）1 台分。PnP / GATT / Watcher で共用。</summary>
internal sealed record PairedBluetoothDevice(string Address, string Name, bool? IsConnected, string AepId, bool IsLowEnergy)
{
    internal const string DeviceAddressProperty = "System.Devices.Aep.DeviceAddress";
    internal const string IsConnectedProperty = "System.Devices.Aep.IsConnected";

    internal static readonly string[] RequestedProperties = { DeviceAddressProperty, IsConnectedProperty };

    private static readonly Regex TrailingAddressPattern = new(
        @"([0-9A-Fa-f]{2}(?::[0-9A-Fa-f]{2}){5})$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    internal static string ClassicSelector => BluetoothDevice.GetDeviceSelectorFromPairingState(true);

    internal static string LowEnergySelector => BluetoothLEDevice.GetDeviceSelectorFromPairingState(true);

    /// <summary>クラシック BT と BLE のペアリング済みを取得し、同アドレスはまとめる。</summary>
    internal static async Task<IReadOnlyList<PairedBluetoothDevice>> FindAllAsync(List<string>? diag, CancellationToken cancellationToken)
    {
        var byAddress = new Dictionary<string, PairedBluetoothDevice>(StringComparer.Ordinal);
        var order = new List<string>();

        foreach ((string selector, bool isLe) in new[] { (ClassicSelector, false), (LowEnergySelector, true) })
        {
            cancellationToken.ThrowIfCancellationRequested();
            DeviceInformationCollection infos;
            try
            {
                infos = await DeviceInformation
                    .FindAllAsync(selector, RequestedProperties, DeviceInformationKind.AssociationEndpoint)
                    .AsTask(cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                diag?.Add($"AEP: FindAllAsync ({(isLe ? "LE" : "Classic")}) failed: {ex.GetType().Name}: {ex.Message}");
                AppLog.Warn($"Bluetooth デバイスの列挙に失敗しました ({(isLe ? "LE" : "Classic")})。", ex);
                continue;
            }

            diag?.Add($"AEP: {(isLe ? "LE" : "Classic")} paired: {infos.Count}");
            foreach (DeviceInformation info in infos)
            {
                PairedBluetoothDevice? device = FromDeviceInformation(info, isLe);
                if (device is null)
                {
                    diag?.Add($"AEP: skip (no address) {info.Id}");
                    continue;
                }

                if (byAddress.TryGetValue(device.Address, out PairedBluetoothDevice? existing))
                {
                    byAddress[device.Address] = existing with
                    {
                        Name = string.IsNullOrWhiteSpace(existing.Name) ? device.Name : existing.Name,
                        IsConnected = Merge(existing.IsConnected, device.IsConnected),
                    };
                }
                else
                {
                    byAddress[device.Address] = device;
                    order.Add(device.Address);
                }
            }
        }

        return order.Select(a => byAddress[a]).ToList();
    }

    internal static PairedBluetoothDevice? FromDeviceInformation(DeviceInformation info, bool isLowEnergy)
    {
        string? address = GetAddress(info.Id, info.Properties);
        if (address is null)
        {
            return null;
        }

        return new PairedBluetoothDevice(address, info.Name ?? string.Empty, GetIsConnected(info.Properties), info.Id, isLowEnergy);
    }

    internal static string? GetAddress(string aepId, IReadOnlyDictionary<string, object> properties)
    {
        if (properties.TryGetValue(DeviceAddressProperty, out object? raw)
            && raw is string text
            && BluetoothAddress.TryNormalize(text, out string normalized))
        {
            return normalized;
        }

        Match match = TrailingAddressPattern.Match(aepId ?? string.Empty);
        if (match.Success && BluetoothAddress.TryNormalize(match.Groups[1].Value, out string fromId))
        {
            return fromId;
        }

        return null;
    }

    internal static bool? GetIsConnected(IReadOnlyDictionary<string, object> properties)
    {
        return properties.TryGetValue(IsConnectedProperty, out object? raw) && raw is bool b ? b : null;
    }

    private static bool? Merge(bool? a, bool? b)
    {
        if (a == true || b == true)
        {
            return true;
        }

        return a ?? b;
    }
}
