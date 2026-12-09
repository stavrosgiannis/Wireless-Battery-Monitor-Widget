using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Corsair;

/// <summary>
/// Corsair products this provider knows. Headset product ids follow HeadsetControl
/// (lib/devices/corsair_void_rich.hpp: Void, Void Pro, Void Elite, HS70 and their wired variants, which report
/// no battery and so read as offline).
/// </summary>
internal static class CorsairDevices
{
    public const ushort VendorId = 0x1B1C;

    public static readonly IReadOnlyList<IHidBatteryProtocol> Protocols = [new CorsairVoidProtocol()];

    private static readonly ushort[] VoidProductIds =
    [
        0x1B27, 0x0A14, 0x0A16, 0x0A17, 0x0A1D, 0x0A1A, 0x1B2A, 0x1B23,
        0x1B29, 0x0A55, 0x0A51, 0x0A52, 0x0A38, 0x0A4F, 0x0A2B, 0x0A75, 0x0A56,
    ];

    public static readonly IReadOnlyList<DeviceDescriptor> Table =
    [
        .. VoidProductIds.Select(pid => new DeviceDescriptor(VendorId, pid, "Corsair Void Wireless", DeviceKind.Headphones,
            CorsairVoidProtocol.ProtocolId, 0xFFC5, 0x0001)),
    ];
}
