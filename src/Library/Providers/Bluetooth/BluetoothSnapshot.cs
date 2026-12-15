using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.Providers.Bluetooth;

/// <summary>
/// Where <see cref="BluetoothSnapshot.BuildAsync"/> gets a device's kind and battery level from. The
/// provider implements it with its caches, watches and subscriptions; tests with plain answers.
/// </summary>
internal interface IBluetoothDeviceLookup
{
    /// <summary>Kind of the device, from its primary endpoint.</summary>
    Task<DeviceKind> GetKindAsync(BluetoothEndpoint primary);

    /// <summary>DEVPKEY_Bluetooth_Battery of any node in the container (raw value); null when none has it.</summary>
    Task<int?> GetPnpBatteryAsync(Guid containerId);

    /// <summary>GATT Battery Level of one LE endpoint (raw value); null when it has none or can't be read.</summary>
    Task<int?> GetGattBatteryAsync(string endpointId);
}

/// <summary>
/// One read of all connected Bluetooth devices: <see cref="Devices"/> for the provider's snapshot and the
/// <see cref="Connected"/> endpoints they came from (the provider keeps watches only for those).
/// </summary>
internal sealed record BluetoothSnapshot(IReadOnlyList<WirelessDevice> Devices, IReadOnlyList<BluetoothEndpoint> Connected)
{
    /// <summary>
    /// The connected endpoints as devices, one per physical device: a dual-mode device shows up as a Classic
    /// and an LE endpoint with the same container and becomes one device, named, classified and identified
    /// by its Classic endpoint. The battery comes from the PnP property of the container first (what Windows
    /// Settings shows; works for HFP headsets and HID-over-GATT alike); only without it are the group's LE
    /// endpoints asked over GATT, in turn, until one answers. Levels are clamped to 0..100. Sorted by name.
    /// </summary>
    public static async Task<BluetoothSnapshot> BuildAsync(IEnumerable<BluetoothEndpoint> endpoints, IBluetoothDeviceLookup lookup)
    {
        var connected = Group(endpoints);
        var result = new List<WirelessDevice>(connected.Count);
        foreach (var group in connected)
        {
            var primary = group[0];
            var kind = await lookup.GetKindAsync(primary).ConfigureAwait(false);

            int? battery = null;
            if (primary.ContainerId != Guid.Empty)
                battery = ClampPercent(await lookup.GetPnpBatteryAsync(primary.ContainerId).ConfigureAwait(false));

            foreach (var le in group.Where(e => e.IsLowEnergy))
            {
                if (battery is not null) break;
                battery = ClampPercent(await lookup.GetGattBatteryAsync(le.Id).ConfigureAwait(false));
            }

            result.Add(new WirelessDevice(
                primary.Id,
                primary.Name,
                kind,
                primary.IsLowEnergy ? ConnectionType.BluetoothLe : ConnectionType.BluetoothClassic,
                battery is int percent ? new BatteryState(percent, IsCharging: null) : null));
        }

        result.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
        return new BluetoothSnapshot(result, connected.SelectMany(g => g).ToList());
    }

    /// <summary>
    /// Connected endpoints grouped by container (an endpoint without one is a group of its own), each group
    /// with its Classic endpoints first: they name and classify the device better than the LE one.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<BluetoothEndpoint>> Group(IEnumerable<BluetoothEndpoint> endpoints) =>
        endpoints
            .Where(e => e.IsConnected)
            .GroupBy(e => e.ContainerId == Guid.Empty ? (object)e.Id : e.ContainerId)
            .Select(g => (IReadOnlyList<BluetoothEndpoint>)g.OrderBy(e => e.IsLowEnergy).ToList())
            .ToList();

    /// <summary>A level as the device or the PnP property reported it, kept to 0..100.</summary>
    public static int? ClampPercent(int? value) => value is int v ? Math.Clamp(v, 0, 100) : null;
}
