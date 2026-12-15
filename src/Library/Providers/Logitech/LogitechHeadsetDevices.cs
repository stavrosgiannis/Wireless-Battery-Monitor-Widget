using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>
/// Logitech G headsets read with <see cref="LogitechHeadsetProtocol"/> (the PRO X 2 / X 3 LIGHTSPEED with
/// <see cref="LogitechCenturionProtocol"/>): product ids, feature index and
/// voltage curves follow HeadsetControl (lib/devices/logitech_*, protocols/logitech_calibrations.hpp). Mice and
/// keyboards are not here: <see cref="LogitechBatteryReader"/> finds them by HID++ feature discovery.
/// </summary>
internal static class LogitechHeadsetDevices
{
    private const ushort UsagePage = 0xFF43;
    private const ushort Usage = 0x0202;

    private static readonly VoltageCurve G633Curve = new([(4100, 100), (3950, 80), (3850, 60), (3750, 40), (3650, 20), (3500, 10), (3300, 5), (3150, 0)]);
    private static readonly VoltageCurve GProCurve = new([(4150, 100), (3830, 50), (3780, 30), (3740, 20), (3670, 5), (3320, 0)]);
    private static readonly VoltageCurve G533Curve = new([(4200, 100), (3850, 50), (3790, 30), (3750, 20), (3680, 5), (3330, 0)]);

    public static readonly LogitechHeadsetProtocol G633 = new("logitech-headset-g633", 0x08, 0x0A, G633Curve);
    public static readonly LogitechHeadsetProtocol GPro = new("logitech-headset-gpro", 0x06, 0x0D, GProCurve);
    public static readonly LogitechHeadsetProtocol G533 = new("logitech-headset-g533", 0x07, 0x01, G533Curve);

    public static readonly LogitechCenturionProtocol Centurion = new("logitech-centurion", LogitechCenturionProtocol.ProX2Prefix, legacyFallback: true);
    public static readonly LogitechCenturionProtocol CenturionX3 = new("logitech-centurion-x3", LogitechCenturionProtocol.ProX3Prefix, legacyFallback: false);

    public static readonly IReadOnlyList<IHidBatteryProtocol> Protocols = [G633, GPro, G533, Centurion, CenturionX3];

    public static readonly IReadOnlyList<DeviceDescriptor> Table =
    [
        Headset(0x0A5C, "G633", G633.Id),
        Headset(0x0A89, "G635", G633.Id),
        Headset(0x0A5B, "G933", G633.Id),
        Headset(0x0A87, "G935", G633.Id),
        Headset(0x0AB5, "G733", G633.Id),
        Headset(0x0AFE, "G733", G633.Id),
        Headset(0x0AA7, "PRO Wireless Headset", GPro.Id),
        Headset(0x0AAA, "PRO X Wireless", GPro.Id),
        Headset(0x0ABA, "PRO X Wireless", GPro.Id),
        Headset(0x0AFB, "PRO X 2", GPro.Id),
        Headset(0x0AFC, "PRO X 2", GPro.Id),
        Headset(0x0A66, "G533", G533.Id),
        // No HID++ on FF43: the dongle speaks Centurion on interface 3 (HeadsetControl logitech_gpro_x2_lightspeed).
        // Confirmed with this app after issue #20 (2026-12-11).
        new(LogitechDevices.VendorId, 0x0AF7, "PRO X 2 LIGHTSPEED", DeviceKind.Headphones, Centurion.Id, 0xFFA0, 0x0001, SupportLevel.Community),
        // Centurion as on the PRO X 2, but frames start with 50 23 (HeadsetControl logitech_gpro_x3_lightspeed,
        // receiver 0x0B45, interface 3). Issue #28; untested until a user confirms it.
        new(LogitechDevices.VendorId, 0x0B45, "PRO X 3 LIGHTSPEED", DeviceKind.Headphones, CenturionX3.Id, 0xFFA0, 0x0001),
    ];

    private static DeviceDescriptor Headset(ushort productId, string name, string protocol) =>
        new(LogitechDevices.VendorId, productId, name, DeviceKind.Headphones, protocol, UsagePage, Usage);
}
