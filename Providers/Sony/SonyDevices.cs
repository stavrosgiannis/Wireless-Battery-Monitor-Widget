using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Sony;

/// <summary>Sony INZONE dongles, product ids and collections from HeadsetControl (sony_inzone_h5.hpp, sony_inzone_h9_ii.hpp).</summary>
internal static class SonyDevices
{
    public const ushort VendorId = 0x054C;

    public static readonly IReadOnlyList<IHidBatteryProtocol> Protocols = [new SonyInzoneProtocol()];

    public static readonly IReadOnlyList<DeviceDescriptor> Table =
    [
        new(VendorId, 0x0EBF, "Sony INZONE H5", DeviceKind.Headphones, SonyInzoneProtocol.ProtocolId, 0xFF04, 0x0002),
        new(VendorId, 0x0FA8, "Sony INZONE H9 II", DeviceKind.Headphones, SonyInzoneProtocol.ProtocolId, 0xFF04, 0x0001),
    ];
}
