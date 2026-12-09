using Wireless_Battery_Monitor_Widget.Providers.Audeze;
using Wireless_Battery_Monitor_Widget.Providers.Corsair;
using Wireless_Battery_Monitor_Widget.Providers.Epos;
using Wireless_Battery_Monitor_Widget.Providers.Razer;
using Wireless_Battery_Monitor_Widget.Providers.Sony;
using Wireless_Battery_Monitor_Widget.Providers.PlayStation;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;
using Wireless_Battery_Monitor_Widget.Providers.HyperX;
using Wireless_Battery_Monitor_Widget.Providers.Jabra;
using Wireless_Battery_Monitor_Widget.Providers.Logitech;
using Wireless_Battery_Monitor_Widget.Providers.SteelSeries;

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
/// What the providers support, for "Kompatibilität anfragen" (this is where provider tables are named,
/// like the rest of Composition). Logitech covers every HID++ 2.0 mouse and keyboard of the vendor, so
/// its list holds common series as search help, not a complete list (headsets are left out: they often
/// report their battery in ways the reader does not decode yet).
/// </summary>
public static class DeviceCatalog
{
    /// <summary>
    /// Every table-driven HID device table with the protocols it names (one entry per vendor reader). The
    /// families below and the table consistency tests read from here.
    /// </summary>
    internal static IReadOnlyList<(string Vendor, IReadOnlyList<DeviceDescriptor> Devices, IReadOnlyList<IHidBatteryProtocol> Protocols)> HidTables { get; } =
    [
        ("steelseries", SteelSeriesDevices.Table, SteelSeriesDevices.Protocols),
        ("hyperx", HyperXDevices.Table, HyperXDevices.Protocols),
        ("corsair", CorsairDevices.Table, CorsairDevices.Protocols),
        ("logitech", LogitechHeadsetDevices.Table, LogitechHeadsetDevices.Protocols),
        ("razer", RazerDevices.Table, RazerDevices.Protocols),
        ("sony", SonyDevices.Table, SonyDevices.Protocols),
        ("epos", EposDevices.Table, EposDevices.Protocols),
        ("audeze", AudezeDevices.Table, AudezeDevices.Protocols),
        ("jabra", JabraDevices.Table, JabraDevices.Protocols),
        ("playstation", PlayStationDevices.Table, PlayStationDevices.Protocols),
    ];

    public static SupportedFamily[] Families { get; } =
    [
        new("logitech",
            ["G502 X PLUS", "G502 X LIGHTSPEED", "G502 LIGHTSPEED", "PRO X SUPERLIGHT", "PRO X SUPERLIGHT 2", "PRO Wireless",
             "G305", "G309", "G703", "G903", "G604", "G705", "G915", "G915 TKL", "G915 X", "G515",
             "MX Master 3S", "MX Master 3", "MX Anywhere 3S", "MX Keys S", "MX Keys Mini", "MX Mechanical", "MX Ergo",
             "Lift", "Signature M650", "POP Mouse", "POP Keys", "M720 Triathlon", "K850", .. ModelsOf("logitech")],
            ["logitech", "logi", "lightspeed", "unifying", "bolt", "hid++", .. LogitechDevices.ReceiverFamilyNames]),
        new("steelseries",
            [.. ModelsOf("steelseries")],
            ["steelseries", "arctis", "nova", "gamebuds"]),
        new("hyperx",
            [.. ModelsOf("hyperx")],
            ["hyperx", "cloud"]),
        new("corsair",
            [.. ModelsOf("corsair")],
            ["corsair", "void", "hs70", "slipstream", "bragi", "ironclaw", "dark core", "harpoon", "m65", "m75", "k70"]),
        new("razer",
            [.. ModelsOf("razer")],
            ["razer", "deathadder", "viper", "basilisk", "naga", "cobra", "hyperspeed", "pro click"]),
        new("sony",
            [.. ModelsOf("sony")],
            ["sony", "inzone"]),
        new("epos",
            [.. ModelsOf("epos")],
            ["epos", "h3pro", "sennheiser"]),
        new("audeze",
            [.. ModelsOf("audeze")],
            ["audeze", "maxwell"]),
        new("jabra",
            [.. ModelsOf("jabra")],
            ["jabra", "evolve", "link 380", "link 390"]),
        new("playstation",
            [.. ModelsOf("playstation")],
            ["playstation", "ps3", "ps4", "ps5", "dualshock", "dualsense", "sixaxis", "wireless adaptor", "controller", "gamepad"]),
        // XInput, no HID table: the models are the names the reader gives.
        new("xbox",
            ["Xbox 360 Wireless Controller", "Xbox Wireless Controller", "Xbox Elite Wireless Controller",
             "Xbox Elite Wireless Controller Series 2", "Xbox Adaptive Controller"],
            ["xbox", "xinput", "360", "xbox one", "series x", "series s", "elite", "wireless adapter", "controller", "gamepad"]),
        new("bluetooth",
            [],
            ["bluetooth", "airpods", "buds", "sony", "bose", "sennheiser", "headset", "kopfhörer", "earbuds", "smartphone"]),
    ];

    /// <summary>The distinct model names of one vendor's device table.</summary>
    private static IEnumerable<string> ModelsOf(string vendor) =>
        HidTables.Where(t => t.Vendor == vendor).SelectMany(t => t.Devices).Select(d => d.Name).Distinct();
}
