using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.SteelSeries;

/// <summary>
/// SteelSeries products this provider knows. A model that speaks a known protocol is one more entry in
/// <see cref="Table"/>; a model with another protocol also needs its <see cref="IHidBatteryProtocol"/> in
/// <see cref="Protocols"/>. Product ids and reply layouts follow HeadsetControl (lib/devices/steelseries_*).
/// </summary>
internal static class SteelSeriesDevices
{
    public const ushort VendorId = 0x1038;

    /// <summary>
    /// How often the stations are asked. Short, because the Nova Pro base station pushes nothing: a headset
    /// switched off or on (with the station still plugged in) only shows up at the next poll. One status
    /// request per station, the same SteelSeries GG sends all the time.
    /// </summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    /// <summary>Vendor-defined status collection of the Nova generation (Nova Pro, Nova 7/5/3P, Arctis 7+, GameBuds).</summary>
    private const ushort NovaUsagePage = 0xFFC0;
    private const ushort NovaUsage = 0x0001;

    /// <summary>Vendor-defined collection of the older Arctis dongles (Arctis 1/7/Pro, 7X, 7P).</summary>
    private const ushort LegacyUsagePage = 0xFF43;
    private const ushort LegacyUsage = 0x0202;

    /// <summary>Arctis 7 / Pro (2019) / Pro GameDAC: 06 18, level in percent at byte 2, no charging state.</summary>
    public static readonly StatusQueryProtocol Arctis7 = new("steelseries-arctis7",
        new([0x06, 0x18], [0x06, 0x18], 3, LevelOffset: 2, LevelMin: 0, LevelMax: 100));

    /// <summary>Arctis 1 / 7X / 7P: 06 12, state at byte 2 (01 offline), level in percent at byte 3.</summary>
    public static readonly StatusQueryProtocol Arctis1 = new("steelseries-arctis1",
        new([0x06, 0x12], [0x06, 0x12], 4, LevelOffset: 3, LevelMin: 0, LevelMax: 100,
            OfflineOffset: 2, OfflineValues: [0x01]));

    /// <summary>Arctis Nova 7 family, older firmware: 00 B0, level 0..4 at byte 2, state at byte 3 (00 offline, 01/02 charging).</summary>
    public static readonly StatusQueryProtocol Nova7Discrete = new("steelseries-nova7-discrete",
        new([0x00, 0xB0], [0xB0], 4, LevelOffset: 2, LevelMin: 0, LevelMax: 4,
            OfflineOffset: 3, OfflineValues: [0x00], ChargingOffset: 3, ChargingValues: [0x01, 0x02]));

    /// <summary>Arctis Nova 7 family, firmware from Jan 2026 and Gen 2: as above with the level in percent.</summary>
    public static readonly StatusQueryProtocol Nova7Percent = new("steelseries-nova7",
        new([0x00, 0xB0], [0xB0], 4, LevelOffset: 2, LevelMin: 0, LevelMax: 100,
            OfflineOffset: 3, OfflineValues: [0x00], ChargingOffset: 3, ChargingValues: [0x01, 0x02]));

    /// <summary>Arctis 7+: 00 B0, state at byte 1 (01 offline), level 0..4 at byte 2, charging at byte 3 (01).</summary>
    public static readonly StatusQueryProtocol Arctis7Plus = new("steelseries-arctis7plus",
        new([0x00, 0xB0], [0xB0], 4, LevelOffset: 2, LevelMin: 0, LevelMax: 4,
            OfflineOffset: 1, OfflineValues: [0x01], ChargingOffset: 3, ChargingValues: [0x01]));

    /// <summary>Arctis Nova 5 / 5X / 3P / 3X: 00 B0, state at byte 1 (02 offline), level in percent at byte 3, charging at byte 4 (01).</summary>
    public static readonly StatusQueryProtocol Nova5 = new("steelseries-nova5",
        new([0x00, 0xB0], [0xB0], 5, LevelOffset: 3, LevelMin: 0, LevelMax: 100,
            OfflineOffset: 1, OfflineValues: [0x02], ChargingOffset: 4, ChargingValues: [0x01]));

    /// <summary>Arctis Nova Pro Omni GameHub: 01 B0, level in percent at byte 6, state at byte 15 (01 offline, 02 charging).</summary>
    public static readonly StatusQueryProtocol NovaProOmni = new("steelseries-novaproomni",
        new([0x01, 0xB0], [0x01, 0xB0], 16, LevelOffset: 6, LevelMin: 0, LevelMax: 100,
            OfflineOffset: 15, OfflineValues: [0x01], ChargingOffset: 15, ChargingValues: [0x02]));

    /// <summary>The protocols the table entries name.</summary>
    public static readonly IReadOnlyList<IHidBatteryProtocol> Protocols =
    [
        new SteelSeriesNovaProProtocol(), new SteelSeriesGameBudsProtocol(),
        Arctis7, Arctis1, Nova7Discrete, Nova7Percent, Arctis7Plus, Nova5, NovaProOmni,
    ];

    /// <summary>Every supported product.</summary>
    public static readonly IReadOnlyList<DeviceDescriptor> Table =
    [
        Nova(0x12E0, "Arctis Nova Pro Wireless", SteelSeriesNovaProProtocol.ProtocolId, SupportLevel.Verified, baseStation: true),
        Nova(0x12E5, "Arctis Nova Pro Wireless", SteelSeriesNovaProProtocol.ProtocolId, baseStation: true), // "X" variant (Xbox)
        Nova(0x2290, "Arctis Nova Pro Omni", NovaProOmni.Id, baseStation: true),

        Nova(0x2202, "Arctis Nova 7", Nova7Discrete.Id),
        Nova(0x22A1, "Arctis Nova 7", Nova7Percent.Id),
        Nova(0x227E, "Arctis Nova 7 Wireless Gen 2", Nova7Percent.Id),
        Nova(0x2206, "Arctis Nova 7X", Nova7Discrete.Id),
        Nova(0x22A4, "Arctis Nova 7X", Nova7Discrete.Id),
        Nova(0x22A5, "Arctis Nova 7X", Nova7Percent.Id),
        Nova(0x2258, "Arctis Nova 7X v2", Nova7Percent.Id),
        Nova(0x229E, "Arctis Nova 7X v2", Nova7Percent.Id),
        Nova(0x22AD, "Arctis Nova 7X v2", Nova7Percent.Id),
        Nova(0x223A, "Arctis Nova 7 Diablo IV", Nova7Discrete.Id),
        Nova(0x22A9, "Arctis Nova 7 Diablo IV", Nova7Percent.Id),
        Nova(0x227A, "Arctis Nova 7 WoW Edition", Nova7Discrete.Id),
        Nova(0x220A, "Arctis Nova 7P", Nova7Discrete.Id),
        Nova(0x22A7, "Arctis Nova 7P", Nova7Percent.Id),
        Nova(0x2298, "Arctis Nova 7P", Nova7Percent.Id),

        Nova(0x220E, "Arctis 7+", Arctis7Plus.Id),
        Nova(0x2212, "Arctis 7+ PS5", Arctis7Plus.Id),
        Nova(0x2216, "Arctis 7+ Xbox", Arctis7Plus.Id),
        Nova(0x2236, "Arctis 7+ Destiny", Arctis7Plus.Id),

        Nova(0x2232, "Arctis Nova 5", Nova5.Id),
        Nova(0x2253, "Arctis Nova 5X", Nova5.Id),
        Nova(0x2269, "Arctis Nova 3P Wireless", Nova5.Id),
        Nova(0x226D, "Arctis Nova 3X Wireless", Nova5.Id),

        Nova(0x230A, "Arctis GameBuds", SteelSeriesGameBudsProtocol.ProtocolId),

        Legacy(0x1260, "Arctis 7", Arctis7.Id),
        Legacy(0x12AD, "Arctis 7", Arctis7.Id),
        Legacy(0x1252, "Arctis Pro", Arctis7.Id),
        Legacy(0x1280, "Arctis Pro GameDAC", Arctis7.Id),
        Legacy(0x12B3, "Arctis 1 Wireless", Arctis1.Id),
        Legacy(0x12B6, "Arctis 1 Wireless Xbox", Arctis1.Id),
        Legacy(0x12D7, "Arctis 7X", Arctis1.Id),
        Legacy(0x12D5, "Arctis 7P", Arctis1.Id),
    ];

    public static string NameOf(string path) =>
        HidPath.ProductId(path) is ushort pid && Table.FirstOrDefault(d => d.ProductId == pid) is { } device
            ? device.Name
            : "SteelSeries-Headset";

    private static DeviceDescriptor Nova(ushort productId, string name, string protocol,
        SupportLevel support = SupportLevel.Untested, bool baseStation = false) =>
        new(VendorId, productId, name, DeviceKind.Headphones, protocol, NovaUsagePage, NovaUsage, support)
        {
            Connection = baseStation ? ConnectionType.BaseStation : ConnectionType.UsbReceiver,
        };

    private static DeviceDescriptor Legacy(ushort productId, string name, string protocol) =>
        new(VendorId, productId, name, DeviceKind.Headphones, protocol, LegacyUsagePage, LegacyUsage);
}
