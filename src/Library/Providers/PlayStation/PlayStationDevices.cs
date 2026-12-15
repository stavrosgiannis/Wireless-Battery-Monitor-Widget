using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.PlayStation;

/// <summary>
/// Sony PlayStation controllers (PS3 to PS5) on their gamepad collection (Generic Desktop / Game Pad), over USB,
/// the DUALSHOCK 4 USB wireless adapter and Bluetooth. Product ids from the Linux drivers hid-sony and
/// hid-playstation; the report layouts are in <see cref="PlayStationControllerProtocol"/>.
/// </summary>
internal static class PlayStationDevices
{
    public const ushort VendorId = 0x054C;
    public const ushort GenericDesktop = 0x0001;
    public const ushort GamePad = 0x0005;
    public const ushort Joystick = 0x0004;
    public const string AdapterName = "DUALSHOCK 4 USB Wireless Adaptor";

    public static readonly IReadOnlyList<IHidBatteryProtocol> Protocols =
        [.. Enum.GetValues<PlayStationLayout>().Select(layout => new PlayStationControllerProtocol(layout))];

    public static readonly IReadOnlyList<DeviceDescriptor> Table =
    [
        // The DUALSHOCK 3 declares a joystick collection; Windows only gets its reports with a driver (see the protocol).
        Pad(0x0268, "DUALSHOCK 3 Wireless Controller", PlayStationLayout.DualShock3, Joystick),
        Pad(0x05C4, "DUALSHOCK 4 Wireless Controller", PlayStationLayout.DualShock4),
        Pad(0x09CC, "DUALSHOCK 4 Wireless Controller", PlayStationLayout.DualShock4),
        Pad(0x0BA0, "DUALSHOCK 4 Wireless Controller", PlayStationLayout.DualShock4Adapter), // on the USB Wireless Adaptor
        Pad(0x0CE6, "DualSense Wireless Controller", PlayStationLayout.DualSense),
        Pad(0x0DF2, "DualSense Edge Wireless Controller", PlayStationLayout.DualSense),
    ];

    /// <summary>
    /// The name Windows shows for the controller when it is paired over Bluetooth, if it differs from the table's: the
    /// Bluetooth provider lists the controller under that name (without a level), and the same name lets the two
    /// entries merge into one.
    /// </summary>
    public static string? BluetoothName(ushort productId) => productId switch
    {
        0x0268 => "PLAYSTATION(R)3 Controller",
        0x05C4 or 0x09CC => "Wireless Controller",
        _ => null,
    };

    private static DeviceDescriptor Pad(ushort productId, string name, PlayStationLayout layout, ushort usage = GamePad) =>
        new(VendorId, productId, name, DeviceKind.Gamepad, PlayStationControllerProtocol.IdOf(layout), GenericDesktop, usage)
        {
            Connection = layout == PlayStationLayout.DualShock4Adapter ? ConnectionType.UsbReceiver : ConnectionType.UsbCable,
        };
}

/// <summary>Which input report layout a table entry streams; one <see cref="PlayStationControllerProtocol"/> each.</summary>
internal enum PlayStationLayout
{
    DualShock3,
    DualShock4,
    /// <summary>DUALSHOCK 4 behind Sony's USB wireless adapter: USB layout plus a "no controller" bit.</summary>
    DualShock4Adapter,
    DualSense,
}
