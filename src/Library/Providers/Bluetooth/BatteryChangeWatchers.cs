using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Providers.Bluetooth;

/// <summary>
/// Watches the device nodes of one Bluetooth device (one PnP container) for changes of
/// DEVPKEY_Bluetooth_Battery, the value Windows Settings shows. The Bluetooth stack updates that property
/// when the device reports a new level (HFP indicator, HID-over-GATT battery), and the watcher's Updated
/// event delivers the change without polling.
/// </summary>
internal sealed class PnpBatteryWatch : IDisposable
{
    private readonly DeviceWatcher _watcher;
    private readonly string _batteryKey;
    private bool _enumerated;

    /// <param name="onChanged">Called on a background thread when the battery property changes.</param>
    public PnpBatteryWatch(Guid containerId, string batteryKey, Action onChanged)
    {
        _batteryKey = batteryKey;
        _watcher = DeviceInformation.CreateWatcher(
            $"System.Devices.ContainerId:=\"{containerId:B}\"", new[] { batteryKey }, DeviceInformationKind.Device);
        _watcher.Added += (_, info) =>
        {
            // A profile node that connects later (e.g. hands-free after A2DP) may bring the property.
            if (_enumerated && info.Properties.ContainsKey(batteryKey)) onChanged();
        };
        _watcher.Updated += (_, update) =>
        {
            if (update.Properties.ContainsKey(_batteryKey)) onChanged();
        };
        _watcher.Removed += (_, _) => { };
        _watcher.EnumerationCompleted += (_, _) => _enumerated = true;
        _watcher.Start();
    }

    public void Dispose()
    {
        if (_watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
            _watcher.Stop();
    }
}

/// <summary>
/// GATT Battery Level notifications of one BLE device, for devices whose level is not in the PnP property.
/// Holds the device and characteristic open while subscribed; <see cref="Level"/> is the latest value.
/// </summary>
internal sealed class GattBatterySubscription : IGattBatterySubscription
{
    private readonly BluetoothLEDevice _device;
    private readonly GattDeviceService _service;
    private readonly GattCharacteristic _characteristic;
    private readonly Action _onChanged;
    private bool _disposed;

    private GattBatterySubscription(BluetoothLEDevice device, GattDeviceService service,
        GattCharacteristic characteristic, Action onChanged, int? level)
    {
        _device = device;
        _service = service;
        _characteristic = characteristic;
        _onChanged = onChanged;
        Level = level;
        _characteristic.ValueChanged += OnValueChanged;
    }

    /// <summary>Latest battery level in percent; null until the device sent or answered one.</summary>
    public int? Level { get; private set; }

    /// <summary>
    /// Reads the level once and subscribes to notifications. Returns null when the device has no readable
    /// Battery Service (HID devices often block it for apps) or does not support notifications; then
    /// the returned <c>Level</c> may still hold a one-time read.
    /// </summary>
    public static async Task<(GattBatterySubscription? Subscription, int? Level)> TryCreateAsync(string endpointId, Action onChanged)
    {
        BluetoothLEDevice? device = null;
        GattDeviceService? keep = null;
        GattDeviceServicesResult? services = null;
        try
        {
            device = await BluetoothLEDevice.FromIdAsync(endpointId);
            if (device is null) return (null, null);

            services = await device.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Cached);
            if (services.Status != GattCommunicationStatus.Success) return (null, null);

            foreach (var service in services.Services)
            {
                var chars = await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Cached);
                if (chars.Status != GattCommunicationStatus.Success || chars.Characteristics.Count == 0) continue;

                var characteristic = chars.Characteristics[0];
                int? level = await ReadAsync(characteristic);
                if (!characteristic.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Notify)) return (null, level);

                var status = await characteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
                    GattClientCharacteristicConfigurationDescriptorValue.Notify);
                if (status != GattCommunicationStatus.Success) return (null, level);

                keep = service;
                var subscription = new GattBatterySubscription(device, service, characteristic, onChanged, level);
                device = null; // owned by the subscription now
                return (subscription, level);
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("Bluetooth", $"GATT subscription failed for {endpointId}: {ex.Message}");
        }
        finally
        {
            if (services is not null)
                foreach (var service in services.Services.Where(s => !ReferenceEquals(s, keep))) service.Dispose();
            device?.Dispose();
        }
        return (null, null);
    }

    private static async Task<int?> ReadAsync(GattCharacteristic characteristic)
    {
        var read = await characteristic.ReadValueAsync(BluetoothCacheMode.Uncached);
        if (read.Status != GattCommunicationStatus.Success || read.Value.Length == 0) return null;
        using var reader = DataReader.FromBuffer(read.Value);
        return Math.Clamp((int)reader.ReadByte(), 0, 100);
    }

    private void OnValueChanged(GattCharacteristic sender, GattValueChangedEventArgs args)
    {
        if (_disposed || args.CharacteristicValue.Length == 0) return;
        using var reader = DataReader.FromBuffer(args.CharacteristicValue);
        Level = Math.Clamp((int)reader.ReadByte(), 0, 100);
        _onChanged();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _characteristic.ValueChanged -= OnValueChanged;
        _service.Dispose();
        _device.Dispose();
    }
}
