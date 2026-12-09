using System.Text;
using Wireless_Battery_Monitor_Widget.Providers.Logitech;

namespace Wireless_Battery_Monitor_Widget.Tests.Fakes;

/// <summary>
/// A HID++ endpoint without hardware: a receiver with slots or a directly connected device. A request to a
/// slot without a device gets <see cref="EmptySlotAnswer"/>; null there means no answer (the real channel's
/// timeout, returned at once here). Every request is counted per device index.
/// </summary>
internal sealed class FakeHidppChannel(string path, bool isDirect = false) : IHidppChannel
{
    private const byte UnifiedBatteryIndex = 0x06;
    private const byte NameIndex = 0x03;

    public string Path { get; } = path;

    /// <summary>Devices by index (1..6 behind a receiver, 0xFF for a direct device).</summary>
    public Dictionary<byte, FakeHidppDevice> Devices { get; } = [];

    /// <summary>What a slot without a device answers; null: nothing (timeout).</summary>
    public HidppReply? EmptySlotAnswer { get; set; }

    /// <summary>Byte 1 of the connection state register (paired devices); null: the register can't be read.</summary>
    public byte? PairedCount { get; set; }

    public Dictionary<byte, int> RequestsPerIndex { get; } = [];

    public Task<HidppReply?> RequestAsync(byte device, byte feature, byte function, CancellationToken token, params byte[] parameters)
    {
        RequestsPerIndex[device] = RequestsPerIndex.GetValueOrDefault(device) + 1;
        return Task.FromResult(Answer(device, feature, function, parameters));
    }

    private HidppReply? Answer(byte index, byte feature, byte function, byte[] parameters)
    {
        if (index == Hidpp.DirectDeviceIndex && !isDirect) return HidppReply.Fail(0x01); // receiver: invalid sub id
        if (!Devices.TryGetValue(index, out var device)) return EmptySlotAnswer;
        if (!device.Awake) return null;
        if (index == Hidpp.DirectDeviceIndex && feature == 0 && function == 1) return HidppReply.Ok([4, 2, 0]); // ping
        if (feature == 0) // Root.getFeature
        {
            ushort id = (ushort)((parameters[0] << 8) | parameters[1]);
            byte found = id switch
            {
                LogitechBatteryDecoder.FeatureUnifiedBattery when device.Percent is not null => UnifiedBatteryIndex,
                HidppEndpointReader.FeatureNameAndType => NameIndex,
                _ => 0,
            };
            return HidppReply.Ok([found, 0, 0]);
        }
        if (feature == UnifiedBatteryIndex && function == 1) return HidppReply.Ok([(byte)device.Percent!.Value, 0, 0, 0]);
        if (feature == NameIndex)
        {
            var name = Encoding.UTF8.GetBytes(device.Name);
            return function switch
            {
                0 => HidppReply.Ok([(byte)name.Length]),
                1 => HidppReply.Ok([.. name.Skip(parameters[0]).Take(16)]),
                _ => HidppReply.Ok([device.Type]),
            };
        }
        return HidppReply.Fail(0x02);
    }

    public Task<byte[]?> RegisterAsync(byte subId, byte register, CancellationToken token, params byte[] value) =>
        Task.FromResult<byte[]?>(register switch
        {
            HidppEndpointReader.RegisterConnectionState when PairedCount is byte count => [0, count, 0],
            HidppEndpointReader.RegisterNotifications => [0, 0, 0],
            _ => null,
        });
}

/// <summary>A device behind a fake endpoint. <see cref="Percent"/> null: no battery feature.</summary>
internal sealed class FakeHidppDevice(string name, int? percent = 50, byte type = 3)
{
    public string Name { get; } = name;
    public int? Percent { get; set; } = percent;
    public byte Type { get; } = type;
    /// <summary>False: switched off or asleep, nothing answers.</summary>
    public bool Awake { get; set; } = true;
}
