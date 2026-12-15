using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.PlayStation;

/// <summary>
/// The battery byte in the input reports PlayStation controllers stream on their own; nothing is ever sent. Offsets
/// count from the report id, as in the Linux drivers hid-sony (DUALSHOCK 3) and hid-playstation (DUALSHOCK 4,
/// DualSense) and in SDL's HIDAPI drivers:
/// <list type="bullet">
/// <item>DUALSHOCK 3, report 01, byte 30: 00..05 = level (0, 1, 25, 50, 75, 100 %) on battery; EE charging, EF
/// charged (on the cable).</item>
/// <item>DUALSHOCK 4, report 01 (USB, adapter) byte 30 or report 11 (Bluetooth) byte 32: low nibble level 0..10
/// (×10 + 5 %), bit 4 cable. On the cable, 0..9 means charging, 10 / 11 full, anything else a charging error. The
/// adapter sets bit 2 of byte 31 while no controller is connected.</item>
/// <item>DualSense / DualSense Edge, report 01 (USB) byte 53 or report 31 (Bluetooth) byte 54: low nibble level
/// (×10 + 5 %), high nibble 0 discharging, 1 charging, 2 full, anything else an error.</item>
/// </list>
/// Over Bluetooth, DUALSHOCK 4 and DualSense start in a basic mode whose report 01 has no battery byte; only a
/// program that reads their calibration (Steam, DS4Windows, a game using SDL) switches them to the full reports 11 /
/// 31. Switching would break games that read the basic report through DirectInput, so this protocol never does it:
/// a controller in basic mode is shown without a level. The DUALSHOCK 3 sends nothing on Windows without a driver
/// that starts it (Sony's Sixaxis driver, DsHidMini in SXS mode; in its DS4Windows mode DsHidMini shows a DUALSHOCK 4).
/// <para>One instance per <see cref="PlayStationLayout"/>; its id is <see cref="IdOf"/> of the layout.</para>
/// </summary>
internal sealed class PlayStationControllerProtocol(PlayStationLayout layout) : IHidBatteryProtocol
{
    /// <summary>The protocol id of a layout, which table entries name.</summary>
    public static string IdOf(PlayStationLayout layout) => layout switch
    {
        PlayStationLayout.DualShock3 => "playstation-ds3",
        PlayStationLayout.DualShock4 => "playstation-ds4",
        PlayStationLayout.DualShock4Adapter => "playstation-ds4-adapter",
        PlayStationLayout.DualSense => "playstation-dualsense",
        _ => throw new ArgumentOutOfRangeException(nameof(layout)),
    };

    /// <summary>Part of every classic Bluetooth HID path (the HID service class id).</summary>
    private const string BluetoothHidService = "00001124-0000-1000-8000-00805f9b34fb";

    private static readonly int[] DualShock3Levels = [0, 1, 25, 50, 75, 100];

    public string Id { get; } = IdOf(layout);

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device) =>
        [new([], r => r.Length > 0 && ReportIds(layout).Contains(r[0])) { Kind = HidQueryKind.Input }];

    /// <summary>A controller in Bluetooth basic mode only reports on input; the last reading stays meanwhile.</summary>
    public bool KeepLastWhenSilent => true;

    public static bool IsBluetooth(string path) => path.Contains(BluetoothHidService, StringComparison.OrdinalIgnoreCase);

    private static byte[] ReportIds(PlayStationLayout layout) => layout switch
    {
        PlayStationLayout.DualShock4 => [0x01, 0x11],
        PlayStationLayout.DualSense => [0x01, 0x31],
        _ => [0x01],
    };

    /// <summary>Where the battery byte is in report <paramref name="reportId"/>; -1 when this report has none (Bluetooth basic mode).</summary>
    private static int BatteryOffset(PlayStationLayout layout, byte reportId, bool bluetooth) => (layout, reportId) switch
    {
        (PlayStationLayout.DualShock3, 0x01) => 30,
        (PlayStationLayout.DualShock4 or PlayStationLayout.DualShock4Adapter, 0x01) => bluetooth ? -1 : 30,
        (PlayStationLayout.DualShock4, 0x11) => 32,
        (PlayStationLayout.DualSense, 0x01) => bluetooth ? -1 : 53,
        (PlayStationLayout.DualSense, 0x31) => 54,
        _ => -1,
    };

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        var report = replies[0];
        bool bluetooth = IsBluetooth(path);
        if (layout == PlayStationLayout.DualShock4Adapter && report.Length > 31 && (report[31] & 0x04) != 0)
            return null; // adapter without a controller

        var connection = bluetooth ? ConnectionType.BluetoothClassic : device.Connection;
        string name = bluetooth && PlayStationDevices.BluetoothName(device.ProductId) is { } btName ? btName : device.Name;
        int offset = BatteryOffset(layout, report[0], bluetooth);
        BatteryState? battery = null;
        if (offset >= 0 && offset < report.Length)
        {
            byte value = report[offset];
            battery = layout switch
            {
                PlayStationLayout.DualShock3 => DualShock3(value),
                PlayStationLayout.DualSense => DualSense(value),
                _ => DualShock4(value),
            };
            if (layout == PlayStationLayout.DualShock3)
                connection = value >= 0xEE ? ConnectionType.UsbCable : ConnectionType.BluetoothClassic;
        }
        string? receiver = layout == PlayStationLayout.DualShock4Adapter ? PlayStationDevices.AdapterName : null;
        return new WirelessDevice(path, name, device.Kind, connection, battery, receiver);
    }

    internal static BatteryState DualShock3(byte value) =>
        value >= 0xEE ? new BatteryState(100, (value & 0x01) == 0) : new BatteryState(DualShock3Levels[Math.Min((int)value, 5)], false);

    internal static BatteryState? DualShock4(byte value)
    {
        int level = value & 0x0F;
        if ((value & 0x10) == 0) return new BatteryState(Math.Min(level * 10 + 5, 100), false);
        return level switch
        {
            < 10 => new BatteryState(level * 10 + 5, true),
            10 or 11 => new BatteryState(100, false),
            _ => null, // charging error
        };
    }

    internal static BatteryState? DualSense(byte value)
    {
        int percent = Math.Min((value & 0x0F) * 10 + 5, 100);
        return (value >> 4) switch
        {
            0x0 => new BatteryState(percent, false),
            0x1 => new BatteryState(percent, true),
            0x2 => new BatteryState(100, false),
            _ => null, // voltage, temperature or charging error
        };
    }

    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply)
    {
        int offset = reply.Length > 0 ? Math.Max(BatteryOffset(layout, reply[0], false), BatteryOffset(layout, reply[0], true)) : -1;
        return HidReport.Pick(reply, 0, offset);
    }

    /// <summary>Never asked: controllers get no listener (see <see cref="HidQueryKind.Input"/>).</summary>
    public bool IsOtherReply(DeviceDescriptor device, byte[] report) => true;
}
