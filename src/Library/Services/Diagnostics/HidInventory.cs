using System.Text.RegularExpressions;
using Windows.Devices.Enumeration;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

namespace Wireless_Battery_Monitor_Widget.Services.Diagnostics;

/// <summary>One HID top-level collection of a USB device (no path, no serial number).</summary>
internal sealed record HidCollectionInfo(
    ushort VendorId, ushort ProductId, int? Interface, ushort UsagePage, ushort Usage,
    int InputLength, int OutputLength, int FeatureLength, string? Manufacturer, string? Product);

/// <summary>
/// The USB HID collections worth reporting for a device request: those of known peripheral vendors
/// and every vendor-defined collection (usage page 0xFF00 and up), where battery protocols live.
/// Bluetooth HID is left out (see <see cref="BluetoothInventory"/>), and so are virtual devices.
/// Opening a collection without access rights only reads its descriptor data, never input.
/// </summary>
internal static partial class HidInventory
{
    private const string HidInterfaceSelector =
        "System.Devices.InterfaceClassGuid:=\"{4D1E55B2-F16F-11CF-88CB-001111000030}\""
        + " AND System.Devices.InterfaceEnabled:=System.StructuredQueryType.Boolean#True";
    private const string UsagePageKey = "System.DeviceInterface.Hid.UsagePage";
    private const string UsageKey = "System.DeviceInterface.Hid.UsageId";
    private const ushort VendorDefinedPages = 0xFF00;

    /// <summary>Gaming / audio peripheral vendors whose standard collections are reported too.</summary>
    private static readonly HashSet<ushort> PeripheralVendors =
    [
        0x046D, // Logitech
        0x1038, // SteelSeries
        0x1532, // Razer
        0x1B1C, // Corsair
        0x0951, // Kingston / HyperX
        0x03F0, // HP / HyperX
        0x1E7D, // ROCCAT / Turtle Beach
        0x10F5, // Turtle Beach
        0x0B05, // ASUS
        0x054C, // Sony
        0x045E, // Microsoft (Xbox controllers and headsets)
        0x0B0E, // Jabra
        0x1395, // EPOS / Sennheiser
        0x047F, // Plantronics / Poly
        0x258A, // Glorious and others (Sinowealth)
        0x3554, // Pulsar / VXE and others
        0x373B, // Compx (Lamzu, ATK, …)
        0x093A, // Pixart (wireless mice)
        0x2DC8, // 8BitDo
        0x0E6F, // PDP
        0x0F0D, // HORI
        0x2F24, // Endgame Gear and others
    ];

    public static async Task<IReadOnlyList<HidCollectionInfo>> FindAsync()
    {
        var infos = await DeviceInformation.FindAllAsync(HidInterfaceSelector, new[] { UsagePageKey, UsageKey });
        var result = new List<HidCollectionInfo>();
        foreach (var info in infos)
        {
            string path = info.Id;
            if (IsBluetoothOrVirtual(path)) continue;
            if (HidPath.VendorId(path) is not ushort vid || HidPath.ProductId(path) is not ushort pid) continue;
            ushort page = Read(info, UsagePageKey);
            if (!PeripheralVendors.Contains(vid) && page < VendorDefinedPages) continue;
            result.Add(Describe(path, vid, pid, page, Read(info, UsageKey)));
        }
        return result.OrderBy(c => c.VendorId).ThenBy(c => c.ProductId).ThenBy(c => c.Interface).ThenBy(c => c.UsagePage).ToList();
    }

    private static HidCollectionInfo Describe(string path, ushort vid, ushort pid, ushort page, ushort usage)
    {
        int input = 0, output = 0, feature = 0;
        string? manufacturer = null, product = null;
        try
        {
            // No access rights: allowed for every collection, including mice and keyboards.
            using var handle = HidDevice.NativeHid.CreateFile(path, 0,
                HidDevice.NativeHid.FILE_SHARE_READ | HidDevice.NativeHid.FILE_SHARE_WRITE, 0,
                HidDevice.NativeHid.OPEN_EXISTING, 0, 0);
            if (!handle.IsInvalid)
            {
                HidDevice.NativeHid.TryGetReportLengths(handle, out input, out output, out feature);
                manufacturer = HidDevice.NativeHid.ManufacturerString(handle);
                product = HidDevice.NativeHid.ProductString(handle);
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("Diagnostics", $"{vid:X4}:{pid:X4} not readable: {ex.Message}");
        }
        return new HidCollectionInfo(vid, pid, InterfaceNumber(path), page, usage, input, output, feature, manufacturer, product);
    }

    private static ushort Read(DeviceInformation info, string key) =>
        info.Properties.TryGetValue(key, out var value) && value is ushort number ? number : (ushort)0;

    private static bool IsBluetoothOrVirtual(string path) =>
        path.Contains("{00001124-0000-1000-8000-00805f9b34fb}", StringComparison.OrdinalIgnoreCase) // Bluetooth HID
        || path.Contains("{00001812-0000-1000-8000-00805f9b34fb}", StringComparison.OrdinalIgnoreCase) // HID over GATT
        || path.Contains("BTHENUM", StringComparison.OrdinalIgnoreCase)
        || path.Contains("BTHLE", StringComparison.OrdinalIgnoreCase);

    private static int? InterfaceNumber(string path) =>
        InterfacePattern().Match(path) is { Success: true } m ? Convert.ToInt32(m.Groups[1].Value, 16) : null;

    [GeneratedRegex(@"&MI_([0-9A-F]{2})", RegexOptions.IgnoreCase)]
    private static partial Regex InterfacePattern();
}
