using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Providers.Audeze;
using Wireless_Battery_Monitor_Widget.Providers.Corsair;
using Wireless_Battery_Monitor_Widget.Providers.Epos;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;
using Wireless_Battery_Monitor_Widget.Providers.HyperX;
using Wireless_Battery_Monitor_Widget.Providers.Jabra;
using Wireless_Battery_Monitor_Widget.Providers.Logitech;
using Wireless_Battery_Monitor_Widget.Providers.PlayStation;
using Wireless_Battery_Monitor_Widget.Providers.Razer;
using Wireless_Battery_Monitor_Widget.Providers.Sony;
using Wireless_Battery_Monitor_Widget.Providers.SteelSeries;

namespace Wireless_Battery_Monitor_Widget.Composition;

/// <summary>
/// Every table-driven HID vendor, declared once. <c>ProviderRegistration</c> turns each entry into a
/// <see cref="HidProtocolReader"/> provider, and <see cref="DeviceCatalog.HidTables"/> (the query test and the
/// safety tests) and <see cref="DeviceCatalog.Families"/> (the compatibility search) are derived from the same
/// list, so a vendor the app reads is always a vendor whose queries the tests check. Lives in Composition, the
/// only place that names concrete providers.
/// </summary>
internal static class HidVendors
{
    /// <summary>The safety poll of vendors whose readers also listen; only a net under the events.</summary>
    private static readonly TimeSpan DefaultPoll = TimeSpan.FromSeconds(60);

    /// <summary>
    /// In registration order (after Bluetooth and the Logitech HID++ reader): <c>BatteryMonitor</c> keeps the
    /// first provider's device on a tie, and the query test lists the vendors in this order.
    /// </summary>
    public static IReadOnlyList<HidVendor> All { get; } =
    [
        // Joins the "logitech" family of the HID++ reader (whose models and keywords are in DeviceCatalog).
        new(new ProviderInfo("logitech-headsets", "Logitech G headsets", ProviderCapabilities.ChargingState),
            LogitechHeadsetDevices.Table, LogitechHeadsetDevices.Protocols, DefaultPoll,
            Family: "logitech", Keywords: []),
        new(new ProviderInfo("steelseries", "SteelSeries", ProviderCapabilities.ChargingState | ProviderCapabilities.ExtraBatteries),
            SteelSeriesDevices.Table, SteelSeriesDevices.Protocols, SteelSeriesDevices.PollInterval,
            Family: "steelseries", Keywords: ["steelseries", "arctis", "nova", "gamebuds"]),
        new(new ProviderInfo("hyperx", "HyperX", ProviderCapabilities.ChargingState),
            HyperXDevices.Table, HyperXDevices.Protocols, DefaultPoll,
            Family: "hyperx", Keywords: ["hyperx", "cloud"]),
        new(new ProviderInfo("corsair", "Corsair", ProviderCapabilities.ChargingState),
            CorsairDevices.Table, CorsairDevices.Protocols, DefaultPoll,
            Family: "corsair", Keywords: ["corsair", "void", "hs70", "slipstream", "bragi", "ironclaw", "dark core", "harpoon", "m65", "m75", "k70"]),
        // Razer mice push nothing the app can listen to (feature reports only), so the poll is the only regular read.
        new(new ProviderInfo("razer", "Razer", ProviderCapabilities.ChargingState),
            RazerDevices.Table, RazerDevices.Protocols, DefaultPoll,
            Family: "razer", Keywords: ["razer", "deathadder", "viper", "basilisk", "naga", "cobra", "hyperspeed", "pro click"]),
        new(new ProviderInfo("sony", "Sony", ProviderCapabilities.ChargingState),
            SonyDevices.Table, SonyDevices.Protocols, DefaultPoll,
            Family: "sony", Keywords: ["sony", "inzone"]),
        new(new ProviderInfo("epos", "EPOS", ProviderCapabilities.None),
            EposDevices.Table, EposDevices.Protocols, DefaultPoll,
            Family: "epos", Keywords: ["epos", "h3pro", "sennheiser"]),
        new(new ProviderInfo("audeze", "Audeze", ProviderCapabilities.None),
            AudezeDevices.Table, AudezeDevices.Protocols, DefaultPoll,
            Family: "audeze", Keywords: ["audeze", "maxwell"]),
        new(new ProviderInfo("jabra", "Jabra", ProviderCapabilities.ChargingState),
            JabraDevices.Table, JabraDevices.Protocols, DefaultPoll,
            Family: "jabra", Keywords: ["jabra", "evolve", "link 380", "link 390"]),
        // One streamed input report per reading, nothing is sent. Controllers report hundreds of times a second,
        // so they are polled instead of listened to; plugging in and out is still seen at once.
        new(new ProviderInfo("playstation", "PlayStation", ProviderCapabilities.ChargingState),
            PlayStationDevices.Table, PlayStationDevices.Protocols, TimeSpan.FromSeconds(30),
            Family: "playstation", Keywords: ["playstation", "ps3", "ps4", "ps5", "dualshock", "dualsense", "sixaxis", "wireless adaptor", "controller", "gamepad"]),
    ];
}
