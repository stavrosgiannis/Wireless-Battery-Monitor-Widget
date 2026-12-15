using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>
/// Which HID collections the Logitech reader talks to, and how receivers are named.
/// HID++ is the same on every Logitech receiver and device, so all products of the vendor are matched;
/// a new receiver only needs an entry in <see cref="ReceiverFamilies"/> to get the right name.
/// </summary>
internal static class LogitechDevices
{
    public const ushort VendorId = 0x046D;
    private const ushort UsagePage = 0xFF00;

    /// <summary>HID++ long reports (requests and answers).</summary>
    public static readonly HidDeviceFilter LongReports = new(VendorId, UsagePage, 0x0002);

    /// <summary>
    /// HID++ over Bluetooth LE: devices paired directly (MX Master, MX Keys, POP, Lift, …) expose HID++ long reports
    /// on this vendor collection; there are no short reports. The USB G headsets use the same usage, so only
    /// Bluetooth paths (<see cref="IsBluetooth"/>) are taken from it.
    /// </summary>
    public static readonly HidDeviceFilter BleReports = new(VendorId, 0xFF43, 0x0202);

    /// <summary>True for a collection of a Bluetooth device (HID over GATT, or classic Bluetooth HID).</summary>
    public static bool IsBluetooth(string path) =>
        path.Contains("{00001812-", StringComparison.OrdinalIgnoreCase) || path.Contains("BTH", StringComparison.OrdinalIgnoreCase);

    /// <summary>HID++ short reports (HID++ 1.0 error answers).</summary>
    public static readonly HidDeviceFilter ShortReports = new(VendorId, UsagePage, 0x0001);

    /// <summary>Receiver product id → family name; any other receiver is a LIGHTSPEED one.</summary>
    private static readonly Dictionary<ushort, string> ReceiverFamilies = new()
    {
        [0xC548] = "Bolt",
        [0xC52B] = "Unifying",
        [0xC532] = "Unifying",
        [0xC534] = "Unifying",
    };

    private const string DefaultReceiverFamily = "LIGHTSPEED";

    /// <summary>Every receiver family name (search terms for the compatibility check).</summary>
    public static IEnumerable<string> ReceiverFamilyNames => ReceiverFamilies.Values.Append(DefaultReceiverFamily).Distinct();

    public static string ReceiverFamily(ushort? productId) =>
        productId is ushort pid && ReceiverFamilies.TryGetValue(pid, out var name) ? name : DefaultReceiverFamily;
}
