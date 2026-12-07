using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

namespace Wireless_Battery_Monitor_Widget.Providers.SteelSeries;

/// <summary>
/// SteelSeries products this provider knows. To support another model that speaks the same
/// base-station protocol, add its product id here; a model with a different protocol needs its own
/// reader in this folder.
/// </summary>
internal static class SteelSeriesDevices
{
    public const ushort VendorId = 0x1038;

    /// <summary>Arctis Nova Pro Wireless base stations: product id → display name.</summary>
    public static readonly IReadOnlyDictionary<ushort, string> NovaProBaseStations = new Dictionary<ushort, string>
    {
        [0x12E0] = "Arctis Nova Pro Wireless",
        [0x12E5] = "Arctis Nova Pro Wireless", // "X" variant (Xbox)
    };

    /// <summary>Vendor-defined status collection of the Nova Pro base stations (64-byte reports).</summary>
    public static readonly HidDeviceFilter NovaProStatus = new(VendorId, 0xFFC0, 0x0001, [.. NovaProBaseStations.Keys]);

    public static string NameOf(string path) =>
        HidPath.ProductId(path) is ushort pid && NovaProBaseStations.TryGetValue(pid, out var name)
            ? name
            : "SteelSeries-Headset";
}
