using System.Globalization;
using System.Text.RegularExpressions;

namespace Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

/// <summary>Reads the ids out of a USB HID interface path such as \\?\HID#VID_046D&amp;PID_C547&amp;MI_02&amp;Col02#…</summary>
internal static partial class HidPath
{
    public static ushort? VendorId(string path) => ParseHex(VendorIdPattern().Match(path));

    public static ushort? ProductId(string path) => ParseHex(ProductIdPattern().Match(path));

    private static ushort? ParseHex(Match match) =>
        match.Success ? ushort.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) : null;

    [GeneratedRegex(@"VID_([0-9A-F]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex VendorIdPattern();

    [GeneratedRegex(@"PID_([0-9A-F]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex ProductIdPattern();
}
