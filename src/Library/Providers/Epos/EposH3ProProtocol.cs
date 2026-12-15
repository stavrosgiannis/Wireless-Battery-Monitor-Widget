using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Providers.Epos;

/// <summary>
/// EPOS H3PRO Hybrid, as documented by HeadsetControl (lib/devices/epos_h3pro_hybrid.hpp): report 0x01, magic EB FE,
/// then little-endian words version 1, type 4 (request), target, payload length, CRC-8 of the payload, and the
/// payload [group, command, values…]. Target 1 is the dongle or the cabled headset, 5 the headset behind the dongle;
/// a reply carries target − 1. Queries used: 01 09 (dongle: headset connected?) and 12 03 (battery percent).
/// <para>
/// One instance per connection: <see cref="Dongle"/> asks the dongle whether the headset is there and then the
/// headset behind it; <see cref="Cable"/> asks the cabled headset directly.
/// </para>
/// </summary>
internal sealed class EposH3ProProtocol : IHidBatteryProtocol
{
    /// <summary>The headset behind its dongle.</summary>
    public const string DongleProtocolId = "epos-h3pro-dongle";
    /// <summary>The headset on its USB cable.</summary>
    public const string CableProtocolId = "epos-h3pro-cable";

    public static readonly EposH3ProProtocol Dongle = new(DongleProtocolId, dongle: true);
    public static readonly EposH3ProProtocol Cable = new(CableProtocolId, dongle: false);

    private readonly bool _dongle;

    private EposH3ProProtocol(string id, bool dongle) => (Id, _dongle) = (id, dongle);

    private const byte ReportId = 0x01;
    private const ushort TargetDevice = 0x0001;
    private const ushort TargetHeadset = 0x0005;
    private const int HeaderSize = 13;
    private static readonly (ushort Group, ushort Id) Connected = (0x01, 0x09);
    private static readonly (ushort Group, ushort Id) Battery = (0x12, 0x03);

    public string Id { get; }

    public IReadOnlyList<HidQuery> Queries(DeviceDescriptor device)
    {
        if (!_dongle) return [Query(TargetDevice, Battery)];
        return [Query(TargetDevice, Connected) with { StopIf = r => Frame(r) is not { Values: [not 0, ..] } }, Query(TargetHeadset, Battery)];
    }

    private static HidQuery Query(ushort target, (ushort Group, ushort Id) command) =>
        new(Request(target, command.Group, command.Id), r => Frame(r) is { } f && f.Group == command.Group && f.Command == command.Id);

    public static byte[] Request(ushort target, ushort group, ushort command)
    {
        byte[] payload = [(byte)group, (byte)(group >> 8), (byte)command, (byte)(command >> 8)];
        byte crc = Crc8(payload);
        return [ReportId, 0xEB, 0xFE, 0x01, 0x00, 0x04, 0x00, (byte)target, (byte)(target >> 8), 0x04, 0x00, crc, 0x00, .. payload];
    }

    /// <summary>CRC-8, polynomial 0x07, start 0xFF.</summary>
    public static byte Crc8(ReadOnlySpan<byte> data)
    {
        byte crc = 0xFF;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++) crc = (crc & 0x80) != 0 ? (byte)((crc << 1) ^ 0x07) : (byte)(crc << 1);
        }
        return crc;
    }

    private sealed record FrameData(ushort Type, ushort Target, ushort Group, ushort Command, ushort[] Values);

    /// <summary>The frame of an input report; null for other reports (media keys) and a bad CRC.</summary>
    private static FrameData? Frame(byte[] r)
    {
        if (r.Length < HeaderSize + 4 || r[0] != ReportId || r[1] != 0xEB || r[2] != 0xFE) return null;
        ushort Word(int o) => (ushort)(r[o] | r[o + 1] << 8);
        int length = Word(9);
        if (length < 4 || length % 2 != 0 || HeaderSize + length > r.Length) return null;
        if (Word(11) != Crc8(r.AsSpan(HeaderSize, length))) return null;
        var values = new ushort[(length - 4) / 2];
        for (int i = 0; i < values.Length; i++) values[i] = Word(HeaderSize + 4 + 2 * i);
        return new FrameData(Word(5), Word(7), Word(13), Word(15), values);
    }

    public WirelessDevice? ToDevice(DeviceDescriptor device, string path, IReadOnlyList<byte[]> replies)
    {
        if (Frame(replies[^1]) is not { Group: 0x12 } battery) return null; // the dongle said: no headset
        ushort expected = (ushort)((_dongle ? TargetHeadset : TargetDevice) - 1);
        if (battery.Target != expected || battery.Values is not [var level, ..] || level > 100) return null;
        return new WirelessDevice(path, device.Name, device.Kind, device.Connection, new BatteryState(level, null));
    }

    public byte[] Fingerprint(DeviceDescriptor device, byte[] reply) => Frame(reply) is { } f
        ? [(byte)f.Group, (byte)f.Target, .. f.Values.SelectMany(v => new[] { (byte)v, (byte)(v >> 8) })]
        : [];

    /// <summary>Media keys and other frames don't need a read; a notification (type 0x0110, e.g. headset connected) does.</summary>
    public bool IsOtherReply(DeviceDescriptor device, byte[] report) => Frame(report) is not { Type: 0x0110 };
}
