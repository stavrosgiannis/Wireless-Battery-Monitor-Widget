using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Razer;

/// <summary>One Razer product id with the protocol values it needs.</summary>
/// <param name="TransactionId">Transaction id of its requests (0x1F, 0x3F, 0x9F or 0xFF).</param>
/// <param name="WaitMicroseconds">Time the device needs between the request and the reply.</param>
/// <param name="Charging">Whether it answers the charging query.</param>
/// <param name="Connection">UsbCable for the mouse on its cable, UsbReceiver for the dongle.</param>
internal sealed record RazerModel(ushort ProductId, string Name, byte TransactionId, int WaitMicroseconds, bool Charging,
    ConnectionType Connection);

/// <summary>
/// Razer battery mice, from the catalog of razer-battery-report (MIT, © Timofey Gelazoniya), which lists every
/// battery mouse of openrazer. Only models that answer on interface 0 (the mouse collection, usage page 1 /
/// usage 2) are here; Basilisk V4 Pro, Viper V4 Pro and the Naga V3 Pro dongle answer on interface 3 and come
/// later, like the Bluetooth link of the Orochi V2 and Razer keyboards and headsets.
/// </summary>
internal static class RazerDevices
{
    public const ushort VendorId = 0x1532;
    private const ushort GenericDesktop = 0x0001;
    private const ushort Mouse = 0x0002;

    public static readonly IReadOnlyList<IHidBatteryProtocol> Protocols = [new RazerProtocol()];

    public static readonly IReadOnlyList<RazerModel> Models =
    [
        new(0x001F, "Razer Naga Epic", 0xFF, 600, true, ConnectionType.UsbCable),
        new(0x0024, "Razer Mamba 2012", 0xFF, 600, true, ConnectionType.UsbCable),
        new(0x0025, "Razer Mamba 2012", 0xFF, 600, true, ConnectionType.UsbReceiver),
        new(0x0032, "Razer Ouroboros", 0xFF, 600, true, ConnectionType.UsbCable),
        new(0x003E, "Razer Naga Epic Chroma", 0xFF, 600, true, ConnectionType.UsbCable),
        new(0x003F, "Razer Naga Epic Chroma", 0xFF, 600, true, ConnectionType.UsbReceiver),
        new(0x0044, "Razer Mamba Chroma", 0xFF, 600, true, ConnectionType.UsbCable),
        new(0x0045, "Razer Mamba Chroma", 0xFF, 600, true, ConnectionType.UsbReceiver),
        new(0x0059, "Razer Lancehead", 0x3F, 600, true, ConnectionType.UsbCable),
        new(0x005A, "Razer Lancehead", 0x3F, 600, true, ConnectionType.UsbReceiver),
        new(0x0062, "Razer Atheris", 0x1F, 400_000, false, ConnectionType.UsbReceiver),
        new(0x006F, "Razer Lancehead Wireless", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x0070, "Razer Lancehead Wireless", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x0072, "Razer Mamba Wireless", 0x3F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x0073, "Razer Mamba Wireless", 0x3F, 31_000, true, ConnectionType.UsbCable),
        new(0x0077, "Razer Pro Click", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x007A, "Razer Viper Ultimate", 0xFF, 59_900, true, ConnectionType.UsbCable),
        new(0x007B, "Razer Viper Ultimate", 0xFF, 59_900, true, ConnectionType.UsbReceiver),
        new(0x007C, "Razer DeathAdder V2 Pro", 0x3F, 59_900, true, ConnectionType.UsbCable),
        new(0x007D, "Razer DeathAdder V2 Pro", 0x3F, 59_900, true, ConnectionType.UsbReceiver),
        new(0x0080, "Razer Pro Click", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x0083, "Razer Basilisk X HyperSpeed", 0xFF, 31_000, false, ConnectionType.UsbReceiver),
        new(0x0086, "Razer Basilisk Ultimate", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x0088, "Razer Basilisk Ultimate", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x008F, "Razer Naga Pro", 0x1F, 600, true, ConnectionType.UsbCable),
        new(0x0090, "Razer Naga Pro", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x0094, "Razer Orochi V2", 0x1F, 400_000, false, ConnectionType.UsbReceiver),
        new(0x009A, "Razer Pro Click Mini", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x009C, "Razer DeathAdder V2 X HyperSpeed", 0x1F, 31_000, false, ConnectionType.UsbReceiver),
        new(0x009E, "Razer Viper Mini SE", 0x1F, 59_900, true, ConnectionType.UsbCable),
        new(0x009F, "Razer Viper Mini SE", 0x1F, 59_900, true, ConnectionType.UsbReceiver),
        new(0x00A5, "Razer Viper V2 Pro", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x00A6, "Razer Viper V2 Pro", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x00A7, "Razer Naga V2 Pro", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x00A8, "Razer Naga V2 Pro", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x00AA, "Razer Basilisk V3 Pro", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x00AB, "Razer Basilisk V3 Pro", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x00AF, "Razer Cobra Pro", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x00B0, "Razer Cobra Pro", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x00B3, "Razer HyperPolling Wireless Dongle", 0x1F, 59_900, true, ConnectionType.UsbReceiver),
        new(0x00B4, "Razer Naga V2 HyperSpeed", 0x1F, 31_000, false, ConnectionType.UsbReceiver),
        new(0x00B6, "Razer DeathAdder V3 Pro", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x00B7, "Razer DeathAdder V3 Pro", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x00B8, "Razer Viper V3 HyperSpeed", 0x1F, 59_900, false, ConnectionType.UsbReceiver),
        new(0x00B9, "Razer Basilisk V3 X HyperSpeed", 0x1F, 31_000, false, ConnectionType.UsbReceiver),
        new(0x00BE, "Razer DeathAdder V4 Pro", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x00BF, "Razer DeathAdder V4 Pro", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x00C0, "Razer Viper V3 Pro", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x00C1, "Razer Viper V3 Pro", 0x1F, 59_900, true, ConnectionType.UsbReceiver),
        new(0x00C2, "Razer DeathAdder V3 Pro", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x00C3, "Razer DeathAdder V3 Pro", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x00C4, "Razer DeathAdder V3 HyperSpeed", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x00C5, "Razer DeathAdder V3 HyperSpeed", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x00C7, "Razer Pro Click V2 Vertical Edition", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x00C8, "Razer Pro Click V2 Vertical Edition", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x00CC, "Razer Basilisk V3 Pro 35K", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x00CD, "Razer Basilisk V3 Pro 35K", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x00D0, "Razer Pro Click V2", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x00D1, "Razer Pro Click V2", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x00D3, "Razer Basilisk Mobile", 0x1F, 31_000, false, ConnectionType.UsbCable),
        new(0x00D4, "Razer Basilisk Mobile", 0x1F, 31_000, false, ConnectionType.UsbReceiver),
        new(0x00D6, "Razer Basilisk V3 Pro 35K Phantom Green Edition", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x00D7, "Razer Basilisk V3 Pro 35K Phantom Green Edition", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x00DA, "Razer Cobra HyperSpeed", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x00DB, "Razer Cobra HyperSpeed", 0x1F, 31_000, true, ConnectionType.UsbReceiver),
        new(0x00DE, "Razer Viper V3 Pro SE", 0x1F, 31_000, true, ConnectionType.UsbCable),
        new(0x00DF, "Razer Viper V3 Pro SE", 0x1F, 59_900, true, ConnectionType.UsbReceiver),
        new(0x00E7, "Razer Naga V3 Pro", 0x1F, 31_000, true, ConnectionType.UsbCable),
    ];

    private static readonly Dictionary<ushort, RazerModel> ByProductId = Models.ToDictionary(m => m.ProductId);

    public static readonly IReadOnlyList<DeviceDescriptor> Table =
        [.. Models.Select(m => new DeviceDescriptor(VendorId, m.ProductId, m.Name, DeviceKind.Mouse, RazerProtocol.ProtocolId,
            GenericDesktop, Mouse) { Connection = m.Connection })];

    public static RazerModel Model(ushort productId) => ByProductId[productId];
}
