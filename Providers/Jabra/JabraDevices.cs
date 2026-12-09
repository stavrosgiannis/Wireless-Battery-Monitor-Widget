using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Jabra;

/// <summary>Jabra Link dongles and USB headsets, product ids and collections from HeadsetControl (jabra_*.hpp).</summary>
internal static class JabraDevices
{
    public const ushort VendorId = 0x0B0E;
    private const ushort UsagePage = 0xFF00;

    public static readonly IReadOnlyList<IHidBatteryProtocol> Protocols = [new JabraGnpProtocol()];

    public static readonly IReadOnlyList<DeviceDescriptor> Table =
    [
        // The dongle doesn't say which headset is paired to it.
        .. Entries([0x24C7, 0x24C8, 0x24C9, 0x24CA], "Jabra headset (Link 380)", 0x0001, JabraGnpProtocol.HeadsetBehindDongle, ConnectionType.UsbReceiver),
        .. Entries([0x2E50, 0x2E51, 0x2E56, 0x2E57], "Jabra headset (Link 390)", 0x0005, JabraGnpProtocol.HeadsetBehindDongle, ConnectionType.UsbReceiver),
        .. Entries([0x2517, 0x2518, 0x2519], "Jabra Evolve2 65 Flex", 0x0001, JabraGnpProtocol.HeadsetOnUsb, ConnectionType.UsbCable),
        .. Entries([0x2546, 0x2547, 0x2548], "Jabra Evolve3 75", 0x0005, JabraGnpProtocol.HeadsetOnUsb, ConnectionType.UsbCable),
    ];

    private static IEnumerable<DeviceDescriptor> Entries(ushort[] productIds, string name, ushort usage, int headset, ConnectionType connection) =>
        productIds.Select(pid => new DeviceDescriptor(VendorId, pid, name, DeviceKind.Headphones, JabraGnpProtocol.ProtocolId, UsagePage, usage)
        {
            Variant = headset,
            Connection = connection,
        });
}
