using System.Globalization;
using TaskBarApp.Diagnostics;
using TaskBarApp.Models;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace TaskBarApp.Providers;

/// <summary>
/// BLE GATT Battery Service（0x180F / Battery Level 0x2A19）から残量を読む。
/// 既に接続中のデバイスだけを対象にし、未接続のデバイスへは接続を起こさない。
/// </summary>
public sealed class GattBatteryProvider : IBatteryProvider, IDiagnosticSource
{
    private const string SourceName = "GATT";

    private static readonly TimeSpan PerDeviceTimeout = TimeSpan.FromSeconds(5);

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
            DeviceInformationCollection infos = await DeviceInformation
                .FindAllAsync(PairedBluetoothDevice.LowEnergySelector, PairedBluetoothDevice.RequestedProperties, DeviceInformationKind.AssociationEndpoint)
                .AsTask(cancellationToken)
                .ConfigureAwait(false);
            diag.Add($"GATT: LE paired: {infos.Count}");

            var results = new List<BatteryReading>(infos.Count);
            foreach (DeviceInformation info in infos)
            {
                cancellationToken.ThrowIfCancellationRequested();
                BatteryReading? reading = await ReadDeviceAsync(info, diag, cancellationToken).ConfigureAwait(false);
                if (reading is not null)
                {
                    results.Add(reading);
                }
            }

            return results;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            diag.Add($"GATT: failed: {ex.GetType().Name}: {ex.Message}");
            AppLog.Error("GattBatteryProvider: 残量の取得に失敗しました。", ex);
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

    private static async Task<BatteryReading?> ReadDeviceAsync(DeviceInformation info, List<string> diag, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(PerDeviceTimeout);
        CancellationToken token = timeout.Token;

        BluetoothLEDevice? device = null;
        string? address = PairedBluetoothDevice.GetAddress(info.Id, info.Properties);
        string name = info.Name ?? string.Empty;
        try
        {
            device = await BluetoothLEDevice.FromIdAsync(info.Id).AsTask(token).ConfigureAwait(false);
            if (device is null)
            {
                diag.Add($"GATT: {info.Id}: FromIdAsync returned null");
                return address is null ? null : Create(address, name, null, ConnectionState.Unknown);
            }

            address = BluetoothAddress.FromUInt64(device.BluetoothAddress);
            if (!string.IsNullOrWhiteSpace(device.Name))
            {
                name = device.Name;
            }

            if (device.ConnectionStatus != BluetoothConnectionStatus.Connected)
            {
                diag.Add($"GATT: {address} \"{name}\": not connected (skip)");
                return Create(address, name, null, ConnectionState.Disconnected);
            }

            int? percent = await ReadBatteryLevelAsync(device, address, diag, token).ConfigureAwait(false);
            return Create(address, name, percent, ConnectionState.Connected);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            diag.Add($"GATT: {address ?? info.Id}: timeout ({PerDeviceTimeout.TotalSeconds:0}s)");
            return address is null ? null : Create(address, name, null, ConnectionState.Unknown);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            diag.Add($"GATT: {address ?? info.Id}: failed: {ex.GetType().Name}: {ex.Message}");
            AppLog.Warn($"GattBatteryProvider: {address ?? info.Id} の読み取りに失敗しました。", ex);
            return address is null ? null : Create(address, name, null, ConnectionState.Unknown);
        }
        finally
        {
            device?.Dispose();
        }
    }

    /// <summary>
    /// サービス・特性の検索はまずキャッシュを使い、見つからなければ 1 回だけデバイスに問い合わせ直す。
    /// 残量の値は常にデバイスから読み直す。
    /// </summary>
    private static async Task<int?> ReadBatteryLevelAsync(BluetoothLEDevice device, string address, List<string> diag, CancellationToken token)
    {
        IReadOnlyList<GattDeviceService> services = await GetBatteryServicesAsync(device, address, diag, token).ConfigureAwait(false);
        try
        {
            if (services.Count == 0)
            {
                return null;
            }

            foreach (GattDeviceService service in services)
            {
                IReadOnlyList<GattCharacteristic> characteristics =
                    await GetBatteryLevelCharacteristicsAsync(service, address, diag, token).ConfigureAwait(false);
                if (characteristics.Count == 0)
                {
                    continue;
                }

                GattReadResult readResult = await characteristics[0]
                    .ReadValueAsync(BluetoothCacheMode.Uncached)
                    .AsTask(token)
                    .ConfigureAwait(false);
                if (readResult.Status != GattCommunicationStatus.Success || readResult.Value is null || readResult.Value.Length < 1)
                {
                    diag.Add($"GATT: {address}: read status={readResult.Status}");
                    continue;
                }

                byte value;
                using (DataReader reader = DataReader.FromBuffer(readResult.Value))
                {
                    value = reader.ReadByte();
                }

                if (value > 100)
                {
                    diag.Add($"GATT: {address}: invalid value {value}");
                    continue;
                }

                diag.Add($"GATT: {address}: {value.ToString(CultureInfo.InvariantCulture)}%");
                return value;
            }

            return null;
        }
        finally
        {
            foreach (GattDeviceService service in services)
            {
                service.Dispose();
            }
        }
    }

    /// <summary>Battery サービスを検索する。Cached で見つからなければ Uncached で 1 回だけ再検索する。</summary>
    private static async Task<IReadOnlyList<GattDeviceService>> GetBatteryServicesAsync(
        BluetoothLEDevice device, string address, List<string> diag, CancellationToken token)
    {
        IReadOnlyList<GattDeviceService>? found = null;
        foreach (BluetoothCacheMode mode in new[] { BluetoothCacheMode.Cached, BluetoothCacheMode.Uncached })
        {
            GattDeviceServicesResult result = await device
                .GetGattServicesForUuidAsync(GattServiceUuids.Battery, mode)
                .AsTask(token)
                .ConfigureAwait(false);

            IReadOnlyList<GattDeviceService> services = result.Services ?? (IReadOnlyList<GattDeviceService>)Array.Empty<GattDeviceService>();
            if (result.Status == GattCommunicationStatus.Success && services.Count > 0)
            {
                found = services;
                break;
            }

            diag.Add($"GATT: {address}: services ({mode}) status={result.Status} count={services.Count}");

            // 失敗時に返ったオブジェクトがあれば再検索前に解放する。
            foreach (GattDeviceService service in services)
            {
                service.Dispose();
            }
        }

        return found ?? Array.Empty<GattDeviceService>();
    }

    /// <summary>Battery Level 特性を検索する。Cached で見つからなければ Uncached で 1 回だけ再検索する。</summary>
    private static async Task<IReadOnlyList<GattCharacteristic>> GetBatteryLevelCharacteristicsAsync(
        GattDeviceService service, string address, List<string> diag, CancellationToken token)
    {
        foreach (BluetoothCacheMode mode in new[] { BluetoothCacheMode.Cached, BluetoothCacheMode.Uncached })
        {
            GattCharacteristicsResult result = await service
                .GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel, mode)
                .AsTask(token)
                .ConfigureAwait(false);

            IReadOnlyList<GattCharacteristic>? characteristics = result.Characteristics;
            if (result.Status == GattCommunicationStatus.Success && characteristics is not null && characteristics.Count > 0)
            {
                return characteristics;
            }

            diag.Add($"GATT: {address}: characteristics ({mode}) status={result.Status} count={characteristics?.Count ?? 0}");
        }

        return Array.Empty<GattCharacteristic>();
    }

    private static BatteryReading Create(string address, string name, int? percent, ConnectionState connection)
    {
        return new BatteryReading(
            address,
            string.IsNullOrWhiteSpace(name) ? address : name,
            percent,
            connection,
            DateTimeOffset.Now,
            SourceName);
    }
}
