using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.HyperX;

/// <summary>
/// HyperX headsets sold under HP's vendor id (0x03F0). Product ids and protocols follow HeadsetControl
/// (lib/devices/hyperx_*). Older Kingston-id models (Cloud Flight, Cloud II Wireless 0951:1718) are not here
/// yet: HeadsetControl talks to them by interface number, without a usage page to find them by.
/// </summary>
internal static class HyperXDevices
{
    public const ushort VendorId = 0x03F0;

    public static readonly IReadOnlyList<IHidBatteryProtocol> Protocols = [new HyperXCloud2Protocol(), new HyperXAlpha2Protocol()];

    public static readonly IReadOnlyList<DeviceDescriptor> Table =
    [
        new(VendorId, 0x0696, "HyperX Cloud II Wireless", DeviceKind.Headphones, HyperXCloud2Protocol.ProtocolId, 0xFF90, 0x0303),
        new(VendorId, 0x018B, "HyperX Cloud II Wireless", DeviceKind.Headphones, HyperXCloud2Protocol.ProtocolId, 0xFF90, 0x0303),
        new(VendorId, 0x08BE, "HyperX Cloud Alpha 2 Wireless", DeviceKind.Headphones, HyperXAlpha2Protocol.ProtocolId, 0xFF13, 0xFF00)
        {
            Connection = ConnectionType.BaseStation,
        },
    ];
}
