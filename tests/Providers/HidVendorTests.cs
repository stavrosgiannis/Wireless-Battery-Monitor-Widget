using Wireless_Battery_Monitor_Widget.Composition;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

/// <summary>
/// <see cref="HidVendors.All"/> is the one declaration of a table-driven vendor: the app registers one reader per
/// entry, and the tables the safety tests check (<see cref="DeviceCatalog.HidTables"/>) and the compatibility search
/// (<see cref="DeviceCatalog.Families"/>) must be derived from exactly that list.
/// </summary>
public class HidVendorTests
{
    [Fact]
    public void Provider_ids_are_unique_and_stable()
    {
        // Ids show up in logs and BatteryMonitor.Providers; the order is the registration order (ties in the merge).
        string[] expected = ["logitech-headsets", "steelseries", "hyperx", "corsair", "razer", "sony", "epos", "audeze", "jabra", "playstation"];
        Assert.Equal(expected, HidVendors.All.Select(v => v.Id));
    }

    [Fact]
    public void Every_registered_vendor_is_in_the_safety_tested_tables()
    {
        Assert.Equal(HidVendors.All.Count, DeviceCatalog.HidTables.Count);
        foreach (var (vendor, table) in HidVendors.All.Zip(DeviceCatalog.HidTables))
        {
            Assert.Equal(vendor.Family, table.Vendor);
            Assert.Same(vendor.Table, table.Devices);
            Assert.Same(vendor.Protocols, table.Protocols);
        }
    }

    [Fact]
    public void The_reader_of_a_vendor_uses_its_table_protocols_and_poll()
    {
        foreach (var vendor in HidVendors.All)
        {
            var reader = vendor.CreateReader(new FakeHidTransport());
            Assert.Same(vendor.Info, reader.Info);
            Assert.Equal(vendor.PollInterval, reader.SafetyPollInterval);
            var products = reader.Filters.SelectMany(f => f.ProductIds.Select(p => (f.VendorId, p, f.UsagePage, f.Usage))).ToHashSet();
            Assert.All(vendor.Table, d => Assert.Contains((d.VendorId, d.ProductId, d.UsagePage, d.Usage), products));
        }
    }

    [Fact]
    public void Every_vendor_has_exactly_one_family_holding_its_keywords()
    {
        foreach (var vendor in HidVendors.All)
        {
            var family = Assert.Single(DeviceCatalog.Families, f => f.Id == vendor.Family);
            Assert.All(vendor.Keywords, k => Assert.Contains(k, family.Keywords));
        }
    }

    [Fact]
    public void Families_keep_their_search_order()
    {
        string[] expected = ["logitech", "steelseries", "hyperx", "corsair", "razer", "sony", "epos", "audeze", "jabra", "playstation", "xbox", "bluetooth"];
        Assert.Equal(expected, DeviceCatalog.Families.Select(f => f.Id));
    }

    [Fact]
    public void The_logitech_family_holds_the_hidpp_series_and_the_headset_table()
    {
        var logitech = DeviceCatalog.Families.Single(f => f.Id == "logitech");
        Assert.Contains("G502 X PLUS", logitech.Models);
        Assert.Contains("lightspeed", logitech.Keywords);
        var headsets = HidVendors.All.Single(v => v.Id == "logitech-headsets");
        Assert.All(headsets.Table, d => Assert.Contains(d.Name, logitech.Models));
    }
}
