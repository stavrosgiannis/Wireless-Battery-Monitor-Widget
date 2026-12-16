using System.Globalization;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Providers.Bluetooth;

/// <summary>
/// <see cref="IBluetoothSource"/> on the WinRT APIs: an AEP <see cref="DeviceWatcher"/>,
/// <see cref="DeviceInformation.FindAllAsync(string, IEnumerable{string}, DeviceInformationKind)"/> for the PnP
/// battery property, <see cref="PnpBatteryWatch"/>, GATT and the device classes. Holds no state; the
/// decisions (what to read when, grouping, clamping, caching) are the provider's.
/// </summary>
internal sealed class WindowsBluetoothSource : IBluetoothSource
{
    // DEVPKEY_Bluetooth_Battery
    private const string BatteryLevelKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";

    public IBluetoothEndpointWatcher CreateEndpointWatcher() => new EndpointWatcher();

    public async Task<int?> ReadPnpBatteryAsync(Guid containerId)
    {
        try
        {
            string aqs = $"System.Devices.ContainerId:=\"{containerId:B}\"";
            var nodes = await DeviceInformation.FindAllAsync(aqs, new[] { BatteryLevelKey }, DeviceInformationKind.Device);
            foreach (var node in nodes)
            {
                if (node.Properties.TryGetValue(BatteryLevelKey, out var value) && value is not null)
                    return Convert.ToInt32(value, CultureInfo.InvariantCulture);
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("Bluetooth", $"PnP read failed for {containerId}: {ex.Message}");
        }
        return null;
    }

    public IDisposable WatchPnpBattery(Guid containerId, Action onChanged) =>
        new PnpBatteryWatch(containerId, BatteryLevelKey, onChanged);

    public async Task<(IGattBatterySubscription? Subscription, int? Level)> SubscribeGattBatteryAsync(string endpointId, Action onChanged)
    {
        var (subscription, level) = await GattBatterySubscription.TryCreateAsync(endpointId, onChanged).ConfigureAwait(false);
        return (subscription, level);
    }

    public async Task<int?> ReadGattBatteryAsync(string endpointId)
    {
        try
        {
            using var device = await BluetoothLEDevice.FromIdAsync(endpointId);
            if (device is null) return null;

            var servicesResult = await device.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Cached);
            if (servicesResult.Status != GattCommunicationStatus.Success) return null;

            try
            {
                foreach (var service in servicesResult.Services)
                {
                    var chars = await service.GetCharacteristicsForUuidAsync(
                        GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Cached);
                    if (chars.Status != GattCommunicationStatus.Success || chars.Characteristics.Count == 0) continue;

                    var read = await chars.Characteristics[0].ReadValueAsync(BluetoothCacheMode.Uncached);
                    if (read.Status != GattCommunicationStatus.Success || read.Value.Length == 0) continue;

                    using var reader = DataReader.FromBuffer(read.Value);
                    return reader.ReadByte();
                }
            }
            finally
            {
                foreach (var service in servicesResult.Services) service.Dispose();
            }
        }
        catch (Exception ex)
        {
            // HID devices often block the Battery Service for apps; that's expected.
            AppLog.Info("Bluetooth", $"GATT read failed for {endpointId}: {ex.Message}");
        }
        return null;
    }

    public async Task<DeviceKind> ClassifyAsync(BluetoothEndpoint endpoint)
    {
        if (endpoint.IsLowEnergy)
        {
            using var le = await BluetoothLEDevice.FromIdAsync(endpoint.Id);
            return le is not null ? BluetoothKindClassifier.FromAppearance(le.Appearance.RawValue) : DeviceKind.Unknown;
        }
        using var bt = await BluetoothDevice.FromIdAsync(endpoint.Id);
        return bt is not null ? BluetoothKindClassifier.FromClassOfDevice(bt.ClassOfDevice.RawValue) : DeviceKind.Unknown;
    }

    /// <summary>A <see cref="DeviceWatcher"/> over the paired Classic and LE association endpoints.</summary>
    private sealed class EndpointWatcher : IBluetoothEndpointWatcher
    {
        private readonly DeviceWatcher _watcher;

        public EndpointWatcher()
        {
            string selector =
                $"({BluetoothDevice.GetDeviceSelectorFromPairingState(true)}) OR " +
                $"({BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)})";

            _watcher = DeviceInformation.CreateWatcher(
                selector,
                new[] { BluetoothEndpoint.IsConnectedKey, BluetoothEndpoint.ContainerIdKey, BluetoothEndpoint.ProtocolIdKey },
                DeviceInformationKind.AssociationEndpoint);
            _watcher.Added += (_, info) => Added?.Invoke(info.Id, info.Name, info.Properties);
            _watcher.Updated += (_, update) => Updated?.Invoke(update.Id, update.Properties);
            _watcher.Removed += (_, update) => Removed?.Invoke(update.Id);
            _watcher.EnumerationCompleted += (_, _) => EnumerationCompleted?.Invoke();
            _watcher.Stopped += (sender, _) => Stopped?.Invoke(sender.Status == DeviceWatcherStatus.Aborted);
        }

        public event Action<string, string, IReadOnlyDictionary<string, object>>? Added;
        public event Action<string, IReadOnlyDictionary<string, object>>? Updated;
        public event Action<string>? Removed;
        public event Action? EnumerationCompleted;
        public event Action<bool>? Stopped;

        public void Start() => _watcher.Start();

        public void Stop()
        {
            if (_watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
                _watcher.Stop();
        }
    }
}
