using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Audeze;

/// <summary>Audeze headsets, product ids and collection from HeadsetControl (audeze_maxwell.hpp, audeze_maxwell2.hpp).</summary>
internal static class AudezeDevices
{
    public const ushort VendorId = 0x3329;

    public static readonly IReadOnlyList<IHidBatteryProtocol> Protocols = [new AudezeMaxwellProtocol()];

    public static readonly IReadOnlyList<DeviceDescriptor> Table =
    [
        Maxwell(0x4B19, "Audeze Maxwell"),
        Maxwell(0x4B18, "Audeze Maxwell"),
        Maxwell(0x4B1E, "Audeze Maxwell") with { Connection = ConnectionType.UsbCable },
        Maxwell(0x4B29, "Audeze Maxwell 2"),
        Maxwell(0x4B28, "Audeze Maxwell 2"),
        Maxwell(0x4BA9, "Audeze Maxwell 2"),
    ];

    private static DeviceDescriptor Maxwell(ushort productId, string name) =>
        new(VendorId, productId, name, DeviceKind.Headphones, AudezeMaxwellProtocol.ProtocolId, 0xFF13, 0x0001);
}
