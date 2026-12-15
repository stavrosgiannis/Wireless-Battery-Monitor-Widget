using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;
using Wireless_Battery_Monitor_Widget.Providers.Logitech;

namespace Wireless_Battery_Monitor_Widget.Composition;

/// <summary>One family of supported devices for the compatibility search; texts come from the UI resources.</summary>
/// <param name="Id">"logitech", "steelseries", "bluetooth": the UI shows Catalog_&lt;Id&gt;_Title / _Detail.</param>
/// <param name="Models">Known model names, shown when they match the search.</param>
/// <param name="Keywords">Further search terms (vendor, receiver, series).</param>
public sealed record SupportedFamily(string Id, string[] Models, string[] Keywords)
{
    /// <summary>The models matching <paramref name="query"/>, or every model when a keyword matches; empty: no match.</summary>
    public IReadOnlyList<string> Match(string query)
    {
        string q = query.Trim();
        if (q.Length == 0) return Array.Empty<string>();
        var models = Models.Where(m => Contains(m, q) || Contains(q, m)).ToList();
        if (models.Count > 0) return models;
        return Keywords.Any(k => Contains(q, k) || (q.Length >= 3 && Contains(k, q))) ? Models : Array.Empty<string>();
    }

    private static bool Contains(string text, string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// What the providers support, for <c>SectionCompatibility</c> and the query test. The table-driven vendors come
/// from <see cref="HidVendors.All"/>; only the readers with their own code (Logitech HID++, Xbox, Bluetooth) are
/// described here. Logitech covers every HID++ 2.0 mouse and keyboard of the vendor, so its list holds common
/// series as search help, not a complete list (its headsets come from the "logitech-headsets" table).
/// </summary>
public static class DeviceCatalog
{
    /// <summary>
    /// Every table-driven HID device table with the protocols it names, one entry per <see cref="HidVendors.All"/>
    /// entry and in that order. <c>Vendor</c> is the vendor's search family (so "logitech" for the headset table).
    /// The query test and the table consistency tests read from here.
    /// </summary>
    internal static IReadOnlyList<(string Vendor, IReadOnlyList<DeviceDescriptor> Devices, IReadOnlyList<IHidBatteryProtocol> Protocols)> HidTables { get; } =
        [.. HidVendors.All.Select(v => (v.Family, v.Table, v.Protocols))];

    /// <summary>The Logitech HID++ reader finds its devices itself: common series as search help.</summary>
    private static readonly SupportedFamily LogitechHidpp = new("logitech",
        ["G502 X PLUS", "G502 X LIGHTSPEED", "G502 LIGHTSPEED", "PRO X SUPERLIGHT", "PRO X SUPERLIGHT 2", "PRO Wireless",
         "G305", "G309", "G703", "G903", "G604", "G705", "G915", "G915 TKL", "G915 X", "G515",
         "MX Master 3S", "MX Master 3", "MX Anywhere 3S", "MX Keys S", "MX Keys Mini", "MX Mechanical", "MX Ergo",
         "Lift", "Signature M650", "POP Mouse", "POP Keys", "M720 Triathlon", "K850"],
        ["logitech", "logi", "lightspeed", "unifying", "bolt", "hid++", .. LogitechDevices.ReceiverFamilyNames]);

    /// <summary>Families without a HID table, after the table-driven ones.</summary>
    private static readonly SupportedFamily[] OtherFamilies =
    [
        // XInput, no HID table: the models are the names the reader gives.
        new("xbox",
            ["Xbox 360 Wireless Controller", "Xbox Wireless Controller", "Xbox Elite Wireless Controller",
             "Xbox Elite Wireless Controller Series 2", "Xbox Adaptive Controller"],
            ["xbox", "xinput", "360", "xbox one", "series x", "series s", "elite", "wireless adapter", "controller", "gamepad"]),
        new("bluetooth",
            [],
            ["bluetooth", "airpods", "buds", "sony", "bose", "sennheiser", "headset", "kopfhörer", "earbuds", "smartphone"]),
    ];

    /// <summary>
    /// In search order: Logitech (HID++ series, then its headset table), each table-driven vendor in
    /// <see cref="HidVendors.All"/> order, then Xbox and Bluetooth.
    /// </summary>
    public static SupportedFamily[] Families { get; } = BuildFamilies();

    private static SupportedFamily[] BuildFamilies()
    {
        var families = new List<SupportedFamily> { LogitechHidpp };
        foreach (var vendor in HidVendors.All)
        {
            string[] models = [.. vendor.Table.Select(d => d.Name).Distinct()];
            int i = families.FindIndex(f => f.Id == vendor.Family);
            if (i < 0)
                families.Add(new(vendor.Family, models, [.. vendor.Keywords]));
            else
                families[i] = families[i] with
                {
                    Models = [.. families[i].Models, .. models],
                    Keywords = [.. families[i].Keywords, .. vendor.Keywords.Except(families[i].Keywords)],
                };
        }
        families.AddRange(OtherFamilies);
        return [.. families];
    }
}
