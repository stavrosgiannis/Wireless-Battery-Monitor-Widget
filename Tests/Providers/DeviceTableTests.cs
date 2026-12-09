using Wireless_Battery_Monitor_Widget.Composition;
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
        ["logitech-headset-g633"] = ["11FF080A"],     // HID++ battery voltage, getBatteryInfo
        ["logitech-headset-gpro"] = ["11FF060D"],
        ["logitech-headset-g533"] = ["11FF0701"],
    };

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
        foreach (var (_, device, _) in All())
        {
            Assert.False(string.IsNullOrWhiteSpace(device.Name));
            Assert.NotEqual(Wireless_Battery_Monitor_Widget.Core.Devices.DeviceKind.Unknown, device.Kind);
            Assert.True(device.UsagePage >= 0xFF00, $"{device.Name}: usage page {device.UsagePage:X4} is not vendor-defined");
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
            Assert.True(KnownQueries.TryGetValue(protocol.Id, out var allowed), $"{protocol.Id}: no reviewed queries");
            foreach (var query in protocol.Queries(device))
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
