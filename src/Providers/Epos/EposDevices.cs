using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Epos;

/// <summary>EPOS (Sennheiser gaming) headsets, from HeadsetControl (epos_h3pro_hybrid.hpp).</summary>
internal static class EposDevices
{
    public const ushort VendorId = 0x1395;

    public static readonly IReadOnlyList<IHidBatteryProtocol> Protocols = [new EposH3ProProtocol()];

    public static readonly IReadOnlyList<DeviceDescriptor> Table =
    [
        new(VendorId, 0x0303, "EPOS H3PRO Hybrid", DeviceKind.Headphones, EposH3ProProtocol.ProtocolId, 0xFFFF, 0x0001)
        {
            Variant = EposH3ProProtocol.Dongle,
        },
        new(VendorId, 0x0101, "EPOS H3PRO Hybrid", DeviceKind.Headphones, EposH3ProProtocol.ProtocolId, 0xFFFF, 0x0001)
        {
            Connection = ConnectionType.UsbCable,
        },
    ];
}
