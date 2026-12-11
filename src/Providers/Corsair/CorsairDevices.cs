using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Corsair;

/// <summary>
/// Corsair products this provider knows. Headset product ids follow HeadsetControl
/// (lib/devices/corsair_void_rich.hpp: Void, Void Pro, Void Elite, HS70 and their wired variants, which report
/// no battery and so read as offline). Bragi mice and keyboards follow OpenRGB's Corsair V2 detector (interface 1,
/// usage page FF42); the K57 is left out, it uses another command byte. The Virtuoso SE / XT headsets follow
/// HeadsetControl (lib/devices/corsair_virtuoso_xt.hpp), which reads them with Bragi on numbered reports.
/// </summary>
internal static class CorsairDevices
{
    public const ushort VendorId = 0x1B1C;

    public static readonly IReadOnlyList<IHidBatteryProtocol> Protocols = [new CorsairVoidProtocol(), new CorsairBragiProtocol(), CorsairBragiProtocol.Headset()];

    private static readonly ushort[] VoidProductIds =
    [
        0x1B27, 0x0A14, 0x0A16, 0x0A17, 0x0A1D, 0x0A1A, 0x1B2A, 0x1B23,
        0x1B29, 0x0A55, 0x0A51, 0x0A52, 0x0A38, 0x0A4F, 0x0A2B, 0x0A75, 0x0A56,
    ];

    private const ushort BragiUsagePage = 0xFF42;
    private const ushort BragiUsage = 0x0001;

    /// <summary>Wireless Bragi devices by the product id they have on their cable (and report behind a receiver).</summary>
    private static readonly (ushort ProductId, string Name, DeviceKind Kind)[] BragiWireless =
    [
        (0x1B4B, "Corsair Dark Core RGB SE", DeviceKind.Mouse),
        (0x1B7E, "Corsair Dark Core RGB Pro SE", DeviceKind.Mouse),
        (0x1B5E, "Corsair Harpoon RGB Wireless", DeviceKind.Mouse),
        (0x1B4C, "Corsair Ironclaw RGB Wireless", DeviceKind.Mouse),
        (0x2B32, "Corsair Ironclaw RGB Wireless SE", DeviceKind.Mouse),
        (0x1BB5, "Corsair M65 RGB Ultra Wireless", DeviceKind.Mouse),
        (0x1BF1, "Corsair M75 Wireless", DeviceKind.Mouse),
        (0x1BB6, "Corsair K70 PRO MINI Wireless", DeviceKind.Keyboard),
        (0x1BD3, "Corsair K70 PRO MINI Wireless", DeviceKind.Keyboard),
    ];

    /// <summary>Slipstream receivers: the generic ones and those sold with one mouse.</summary>
    private static readonly (ushort ProductId, string Name)[] BragiReceivers =
    [
        (0x1BA6, "Corsair Slipstream Wireless"),
        (0x1B65, "Corsair Slipstream Wireless"),
        (0x1B66, "Corsair Slipstream Wireless"),
        (0x1BDC, "Corsair M75 Wireless"),
        (0x2B00, "Corsair Ironclaw RGB Wireless SE"),
    ];

    /// <summary>
    /// Virtuoso headsets on Bragi: receiver or cable product id, and whether the headset answers for itself (08) or,
    /// like a receiver, as the device behind it (09). HeadsetControl: only the wired XT answers for itself.
    /// </summary>
    private static readonly (ushort ProductId, string Name, bool Wired, bool Self)[] BragiHeadsets =
    [
        (0x0A3E, "Corsair Virtuoso SE Wireless", false, false),
        (0x0A3D, "Corsair Virtuoso SE Wireless", true, false),
        (0x0A64, "Corsair Virtuoso RGB Wireless XT", false, false),
        (0x0A62, "Corsair Virtuoso RGB Wireless XT", true, true),
    ];

    public static readonly IReadOnlyList<DeviceDescriptor> Table =
    [
        .. VoidProductIds.Select(pid => new DeviceDescriptor(VendorId, pid, "Corsair Void Wireless", DeviceKind.Headphones,
            CorsairVoidProtocol.ProtocolId, 0xFFC5, 0x0001)),
        .. BragiWireless.Select(d => new DeviceDescriptor(VendorId, d.ProductId, d.Name, d.Kind,
            CorsairBragiProtocol.ProtocolId, BragiUsagePage, BragiUsage) { Connection = ConnectionType.UsbCable }),
        // The kind is a guess until the receiver says which device is behind it (most Slipstream devices are mice).
        .. BragiReceivers.Select(r => new DeviceDescriptor(VendorId, r.ProductId, r.Name, DeviceKind.Mouse,
            CorsairBragiProtocol.ProtocolId, BragiUsagePage, BragiUsage) { Variant = CorsairBragiProtocol.ReceiverChild }),
        .. BragiHeadsets.Select(h => new DeviceDescriptor(VendorId, h.ProductId, h.Name, DeviceKind.Headphones,
            CorsairBragiProtocol.HeadsetProtocolId, BragiUsagePage, BragiUsage)
        {
            Variant = h.Self ? 0 : CorsairBragiProtocol.ReceiverChild,
            Connection = h.Wired ? ConnectionType.UsbCable : ConnectionType.UsbReceiver,
        }),
    ];

    /// <summary>Name and kind of a wireless Bragi device by the product id a receiver reports; null if unknown.</summary>
    public static (string Name, DeviceKind Kind)? Wireless(int productId) =>
        BragiWireless.FirstOrDefault(d => d.ProductId == productId) is { Name: not null } d ? (d.Name, d.Kind) : null;
}
