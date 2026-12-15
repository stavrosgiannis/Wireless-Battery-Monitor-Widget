using System.Globalization;
using System.Text.RegularExpressions;

namespace Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

/// <summary>
/// Selects HID top-level collections by vendor id, usage page / usage and optionally product ids.
/// Each vendor reader declares its supported devices with one or more of these.
/// </summary>
/// <param name="ProductIds">Supported product ids; empty means every product of the vendor.</param>
internal sealed record HidDeviceFilter(ushort VendorId, ushort UsagePage, ushort Usage, params ushort[] ProductIds)
{
    /// <summary>True when an interface path (…VID_1038&amp;PID_12E0…) belongs to this filter.</summary>
    public bool Matches(string path) =>
        HidPath.VendorId(path) == VendorId
        && (ProductIds.Length == 0 || HidPath.ProductId(path) is ushort pid && ProductIds.Contains(pid));
}

/// <summary>
/// Reads ids out of a HID interface path such as \?\HID#VID_046D&amp;PID_C547&amp;MI_02&amp;Col02#…, or a Bluetooth
/// one: …_Dev_VID&amp;02046d_PID&amp;b023… (Bluetooth LE) or …_VID&amp;0002046d_PID&amp;b01e… (classic); the 02 / 0002
/// prefix says the id is a USB vendor id.
/// </summary>
internal static partial class HidPath
{
    public static ushort? VendorId(string path) => ParseHex(VendorIdPattern().Match(path));

    public static ushort? ProductId(string path) => ParseHex(ProductIdPattern().Match(path));

    private static ushort? ParseHex(Match match) =>
        match.Success ? ushort.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) : null;

    [GeneratedRegex(@"VID(?:_|&0002|&02)([0-9A-F]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex VendorIdPattern();

    [GeneratedRegex(@"PID[_&]([0-9A-F]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex ProductIdPattern();
}
