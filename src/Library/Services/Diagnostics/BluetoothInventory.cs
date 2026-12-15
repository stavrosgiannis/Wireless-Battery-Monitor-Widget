using System.Globalization;
using System.Text.RegularExpressions;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace Wireless_Battery_Monitor_Widget.Services.Diagnostics;

/// <summary>A connected Bluetooth device as reported for a device request (no address).</summary>
/// <param name="ClassOrAppearance">Major/minor device class (Classic) or GAP appearance (LE), hex; null if unknown.</param>
/// <param name="HasBatteryValue">Windows exposes a battery level for it (what this app reads).</param>
internal sealed record BluetoothDeviceInfo(string Name, bool IsLowEnergy, string? ClassOrAppearance, bool HasBatteryValue);

/// <summary>
/// Connected, paired Bluetooth devices. Device names can contain a person's name ("Anna's AirPods",
/// "iPhone von Anna"); that part is replaced by a placeholder before anything is shown or sent.
/// </summary>
internal static partial class BluetoothInventory
{
    private const string IsConnectedKey = "System.Devices.Aep.IsConnected";
    private const string ContainerIdKey = "System.Devices.Aep.ContainerId";
    private const string ClassMajorKey = "System.Devices.Aep.Bluetooth.Cod.Major";
    private const string ClassMinorKey = "System.Devices.Aep.Bluetooth.Cod.Minor";
    private const string AppearanceKey = "System.Devices.Aep.Bluetooth.Le.Appearance";
    private const string BatteryLevelKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2"; // DEVPKEY_Bluetooth_Battery
    private const string NamePlaceholder = "‹Name›";

    public static async Task<IReadOnlyList<BluetoothDeviceInfo>> FindAsync()
    {
        string[] keys = [IsConnectedKey, ContainerIdKey, ClassMajorKey, ClassMinorKey, AppearanceKey];
        var result = new List<BluetoothDeviceInfo>();
        foreach (bool isLe in new[] { false, true })
        {
            string selector = isLe
                ? BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)
                : BluetoothDevice.GetDeviceSelectorFromPairingState(true);
            var infos = await DeviceInformation.FindAllAsync(selector, keys, DeviceInformationKind.AssociationEndpoint);
            foreach (var info in infos)
            {
                if (!(info.Properties.TryGetValue(IsConnectedKey, out var c) && c is true)) continue;
                result.Add(new BluetoothDeviceInfo(
                    RedactPersonalName(info.Name), isLe, ClassOrAppearance(info, isLe), await HasBatteryValueAsync(info)));
            }
        }
        return result.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>LE: the GAP appearance ("0x3C2"); Classic: major/minor device class ("0x5/0x1").</summary>
    private static string? ClassOrAppearance(DeviceInformation info, bool isLe)
    {
        if (isLe) return Hex(info, AppearanceKey);
        return Hex(info, ClassMajorKey) is { } major ? $"{major}/{Hex(info, ClassMinorKey) ?? "?"}" : null;
    }

    private static string? Hex(DeviceInformation info, string key) =>
        info.Properties.TryGetValue(key, out var value) && value is not null ? $"0x{Convert.ToUInt32(value, CultureInfo.InvariantCulture):X}" : null;

    private static async Task<bool> HasBatteryValueAsync(DeviceInformation info)
    {
        if (!(info.Properties.TryGetValue(ContainerIdKey, out var id) && id is Guid container)) return false;
        string aqs = $"System.Devices.ContainerId:=\"{container:B}\"";
        var nodes = await DeviceInformation.FindAllAsync(aqs, new[] { BatteryLevelKey }, DeviceInformationKind.Device);
        return nodes.Any(n => n.Properties.TryGetValue(BatteryLevelKey, out var level) && level is not null);
    }

    /// <summary>"Anna's AirPods" → "‹Name›'s AirPods", "iPhone von Anna" → "iPhone von ‹Name›".</summary>
    internal static string RedactPersonalName(string name)
    {
        string redacted = PossessivePattern().Replace(name, NamePlaceholder + "$1");
        return OwnerSuffixPattern().Replace(redacted, "$1" + NamePlaceholder);
    }

    [GeneratedRegex(@"^\S+?(['’]s)\b")]
    private static partial Regex PossessivePattern();

    [GeneratedRegex(@"(\b(?:von|de|di|of)\s+)\S.*$", RegexOptions.IgnoreCase)]
    private static partial Regex OwnerSuffixPattern();
}
