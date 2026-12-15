using System.Globalization;
using Wireless_Battery_Monitor_Widget.Catalog;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

/// <summary>Consistency of every table-driven device table (<see cref="DeviceCatalog.HidTables"/>).</summary>
public class DeviceTableTests
{
    /// <summary>
    /// The status requests each protocol may send, by protocol id. Every entry here was checked to be a pure
    /// query (it changes no device setting). A new protocol fails <see cref="Protocols_only_send_known_queries"/>
    /// until its request is reviewed and added.
    /// </summary>
    private static readonly Dictionary<string, string[]> KnownQueries = new()
    {
        // HeadsetControl names each of these a "get" / status request.
        ["steelseries-novapro"] = ["06B0"],
        ["steelseries-novaproomni"] = ["01B0"],
        ["steelseries-gamebuds"] = ["00B0"],
        ["steelseries-nova7-discrete"] = ["00B0"],
        ["steelseries-nova7"] = ["00B0"],
        ["steelseries-arctis7plus"] = ["00B0"],
        ["steelseries-nova5"] = ["00B0"],
        ["steelseries-arctis7"] = ["0618"],
        ["steelseries-arctis1"] = ["0612"],
        ["hyperx-cloud2"] = ["06FFBB02", "06FFBB03"], // CMD_GET_BATTERY_LEVEL, CMD_GET_BATTERY_CHARGING
        ["hyperx-alpha2"] = ["5201", "5002"],         // connection, battery
        ["corsair-void"] = ["C964"],                  // status request (Linux corsair-void: STATUS_REQUEST)
        // ckb-next BRAGI_GET of BRAGI_BATTERY_LEVEL / BRAGI_BATTERY_STATUS, on the device (08); behind a receiver (09)
        // also BRAGI_PID.
        ["corsair-bragi"] = ["0008020F", "00080210"],
        ["corsair-bragi-receiver"] = ["0009020F", "00090210", "00090212"],
        // HeadsetControl corsair_virtuoso_xt.hpp readProperty: the same Bragi GETs on report 02.
        ["corsair-bragi-headset"] = ["0209020F", "02090210"],
        ["corsair-bragi-headset-direct"] = ["0208020F", "02080210"],
        ["logitech-headset-g633"] = ["11FF080A"],     // HID++ battery voltage, getBatteryInfo
        ["logitech-headset-gpro"] = ["11FF060D"],
        ["logitech-headset-g533"] = ["11FF0701"],
        // HeadsetControl Centurion getBattery: Root.getFeature(bridge 0x0003) on the dongle, then through the bridge
        // Root.getFeature(battery 0x0104) and the battery get. The last two are templates with zeros where the
        // bridge and feature index go (HidQuery.Resolve); the fixture pro-x-2-lightspeed.json checks the real bytes.
        ["logitech-centurion"] = ["51050000010003", "510A00001100050000010104", "51080000110003000001"],
        // The same three for the PRO X 3, whose frames start with 50 23 instead of 51 (pro-x-3-lightspeed.json).
        ["logitech-centurion-x3"] = ["5023050000010003", "50230A00001100050000010104", "5023080000110003000001"],
        // HeadsetControl test_epos_h3pro_hybrid.cpp: DONGLE_CONNECTED_REQUEST, battery to the headset / over cable.
        ["epos-h3pro-dongle"] = ["01EBFE01000400010004007A0001000900", "01EBFE0100040005000400A50012000300"],
        ["epos-h3pro-cable"] = ["01EBFE0100040001000400A50012000300"],
        ["audeze-maxwell"] = ["060780055A0300D60C00"], // HeadsetControl getBattery: D6 0C 00 to the headset
        // HeadsetControl: GET STATUS/HS_BATTERY to the headset behind the dongle (04) or on USB (08).
        ["jabra-gnp-dongle"] = ["0504005A461202"],
        ["jabra-gnp-usb"] = ["0508005A461202"],
        ["sony-inzone"] = ["020C0100FC0896C341040102" + "00A1"], // HeadsetControl getSonyBattery: GET BATTERY_INFO, transaction 2
        // openrazer / razer-battery-report: 07 80 get battery, 07 84 get charging status, per transaction id.
        ["razer"] = [.. new byte[] { 0x1F, 0x3F, 0x9F, 0xFF }.SelectMany(tid => new[] { RazerQuery(tid, 0x80), RazerQuery(tid, 0x84) })],
    };

    /// <summary>A Razer get query, spelled out: report id 0, status 0 (new), transaction id, data size 2, class 07,
    /// the command id, no arguments, then the XOR checksum of bytes 2..87 at byte 88 and a zero byte.</summary>
    private static string RazerQuery(byte tid, byte command) =>
        "00" + "00" + tid.ToString("X2", CultureInfo.InvariantCulture) + "000000" + "02" + "07" + command.ToString("X2", CultureInfo.InvariantCulture)
        + new string('0', 80 * 2) + (0x02 ^ 0x07 ^ command).ToString("X2", CultureInfo.InvariantCulture) + "00";

    private static IEnumerable<(string Vendor, DeviceDescriptor Device, IReadOnlyList<IHidBatteryProtocol> Protocols)> All() =>
        DeviceCatalog.HidTables.SelectMany(t => t.Devices.Select(d => (t.Vendor, d, t.Protocols)));

    [Fact]
    public void There_is_at_least_one_table() => Assert.NotEmpty(All());

    [Fact]
    public void No_product_is_listed_twice_across_all_tables()
    {
        var duplicates = All()
            .GroupBy(x => (x.Device.VendorId, x.Device.ProductId, x.Device.UsagePage, x.Device.Usage))
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key.VendorId:X4}:{g.Key.ProductId:X4}");
        Assert.Empty(duplicates);
    }

    [Fact]
    public void Every_entry_names_a_protocol_of_its_table()
    {
        var orphans = All().Where(x => !x.Protocols.Any(p => p.Id == x.Device.Protocol)).Select(x => x.Device.Name);
        Assert.Empty(orphans);
    }

    [Fact]
    public void Protocol_ids_are_unique()
    {
        var ids = DeviceCatalog.HidTables.SelectMany(t => t.Protocols).Select(p => p.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Every_entry_has_a_name_a_kind_and_a_vendor_defined_collection()
    {
        foreach (var (_, device, protocols) in All())
        {
            Assert.False(string.IsNullOrWhiteSpace(device.Name));
            Assert.NotEqual(Wireless_Battery_Monitor_Widget.Core.Devices.DeviceKind.Unknown, device.Kind);
            // Only feature reports may go to a standard (mouse / keyboard) collection: they don't disturb its input.
            // Streamed reports (game controllers) are only read: nothing reaches the collection at all.
            var queries = protocols.Single(p => p.Id == device.Protocol).Queries(device);
            bool featuresOnly = queries.All(q => q.Kind == HidQueryKind.Feature);
            bool readOnly = queries.All(q => q.Kind == HidQueryKind.Input);
            Assert.True(device.UsagePage >= 0xFF00 || featuresOnly || readOnly, $"{device.Name}: usage page {device.UsagePage:X4} is not vendor-defined");
        }
    }

    [Fact]
    public void Each_table_holds_one_vendor_id()
    {
        foreach (var (vendor, devices, _) in DeviceCatalog.HidTables)
            Assert.Single(devices.Select(d => d.VendorId).Distinct());
    }

    [Fact]
    public void Protocols_only_send_known_queries()
    {
        foreach (var (_, device, protocols) in All())
        {
            var protocol = protocols.Single(p => p.Id == device.Protocol);
            var sent = protocol.Queries(device).Where(q => q.Kind != HidQueryKind.Input).ToList(); // Input sends nothing
            if (sent.Count == 0) continue;
            Assert.True(KnownQueries.TryGetValue(protocol.Id, out var allowed), $"{protocol.Id}: no reviewed queries");
            foreach (var query in sent)
                Assert.Contains(Convert.ToHexString(query.Request), allowed);
        }
    }

    [Fact]
    public void Status_layouts_read_only_inside_their_minimum_length()
    {
        foreach (var layout in DeviceCatalog.HidTables.SelectMany(t => t.Protocols).OfType<StatusQueryProtocol>().Select(p => p.Layout))
        {
            int last = new[] { layout.LevelOffset, layout.OfflineOffset, layout.ChargingOffset, layout.ReplyPrefix.Length - 1 }.Max();
            Assert.True(layout.MinLength > last, $"{Convert.ToHexString(layout.Request)}: min length {layout.MinLength} ≤ offset {last}");
            Assert.True(layout.LevelMax > layout.LevelMin);
        }
    }

    [Fact]
    public void Every_model_is_in_the_compatibility_search()
    {
        foreach (var (vendor, devices, _) in DeviceCatalog.HidTables)
        {
            var family = DeviceCatalog.Families.Single(f => f.Id == vendor);
            foreach (var device in devices) Assert.Contains(device.Name, family.Models);
        }
    }

    [Fact]
    public void Searching_a_model_name_finds_it()
    {
        foreach (var (vendor, device, _) in All())
        {
            var family = DeviceCatalog.Families.Single(f => f.Id == vendor);
            Assert.Contains(device.Name, family.Match(device.Name));
        }
    }
}
