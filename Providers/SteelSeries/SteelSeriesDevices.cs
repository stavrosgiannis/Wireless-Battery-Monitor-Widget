using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.SteelSeries;

/// <summary>
/// SteelSeries products this provider knows. A model that speaks a known protocol is one more entry in
/// <see cref="Table"/>; a model with another protocol also needs its <see cref="IHidBatteryProtocol"/> in
/// this folder, added to <see cref="Protocols"/>.
/// </summary>
internal static class SteelSeriesDevices
{
    public const ushort VendorId = 0x1038;

    /// <summary>Vendor-defined status collection of the Nova Pro base stations (64-byte reports).</summary>
    private const ushort NovaProUsagePage = 0xFFC0;
    private const ushort NovaProUsage = 0x0001;

    private const string NovaProName = "Arctis Nova Pro Wireless";

    /// <summary>The protocols the table entries name.</summary>
    public static readonly IReadOnlyList<IHidBatteryProtocol> Protocols = [new SteelSeriesNovaProProtocol()];

    /// <summary>Every supported product.</summary>
    public static readonly IReadOnlyList<DeviceDescriptor> Table =
    [
        NovaPro(0x12E0, SupportLevel.Verified),
        NovaPro(0x12E5, SupportLevel.Untested), // "X" variant (Xbox); same base station per HeadsetControl
    ];

    public static string NameOf(string path) =>
        HidPath.ProductId(path) is ushort pid && Table.FirstOrDefault(d => d.ProductId == pid) is { } device
            ? device.Name
            : "SteelSeries-Headset";

    private static DeviceDescriptor NovaPro(ushort productId, SupportLevel support) =>
        new(VendorId, productId, NovaProName, DeviceKind.Headphones, SteelSeriesNovaProProtocol.ProtocolId,
            NovaProUsagePage, NovaProUsage, support);
}
