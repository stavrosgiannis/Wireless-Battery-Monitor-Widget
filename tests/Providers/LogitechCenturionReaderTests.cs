using Microsoft.Extensions.Time.Testing;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;
using Wireless_Battery_Monitor_Widget.Providers.Logitech;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

/// <summary>
/// The PRO X 2 LIGHTSPEED dongle through the shared reader: the bridge and battery feature indices it reports are
/// used in the following queries (<see cref="HidQuery.Resolve"/>), and the dongle's acknowledgements are skipped.
/// </summary>
public class LogitechCenturionReaderTests
{
    private const string Dongle = @"\\?\HID#VID_046D&PID_0AF7&MI_03&Col03#7&aaa&0&0002#{4d1e55b2-f16f-11cf-88cb-001111000030}";
    private const byte Bridge = 0x02;
    private const byte Battery = 0x06;

    private readonly FakeHidTransport _transport = new();
    private readonly FakeTimeProvider _time = new();
    private readonly List<ReaderEvent> _events = [];

    private HidProtocolReader CreateReader()
    {
        var reader = new HidProtocolReader(new ProviderInfo("test", "Test", ProviderCapabilities.None),
            LogitechHeadsetDevices.Table, LogitechHeadsetDevices.Protocols, _transport, TimeSpan.FromSeconds(60), time: _time);
        reader.Changed += (_, e) => _events.Add(e);
        return reader;
    }

    /// <summary>A 64-byte frame, as the dongle sends them.</summary>
    private static byte[] Frame(params byte[] payload)
    {
        byte[] frame = [0x51, (byte)(payload.Length + 1), 0x00, .. payload];
        Array.Resize(ref frame, 64);
        return frame;
    }

    /// <summary>The headset's answer through the bridge: data after 00 &lt;index&gt; &lt;function | sw&gt;.</summary>
    private static byte[] BridgeAnswer(byte index, byte functionSw, params byte[] data) =>
        Frame([Bridge, 0x10, 0x00, (byte)(3 + data.Length), 0x00, index, functionSw, .. data]);

    private static byte[] Ack => Frame(Bridge, 0x11, 0x00, 0x00);

    /// <summary>A dongle with the bridge at <see cref="Bridge"/> and the battery at <see cref="Battery"/>; null level: headset off.</summary>
    private FakeHidCollection Headset(byte? level, byte state = 0)
    {
        var dongle = _transport.Add(Dongle, 0xFFA0, 0x0001);
        dongle.Answer = request => request switch
        {
            [0x51, _, 0x00, 0x00, 0x01, 0x00, 0x03, ..] => [Frame(0x00, 0x01, Bridge, 0x00, 0x00)],
            [0x51, _, 0x00, Bridge, 0x11, ..] when level is null => [Frame(0xFF, Bridge, 0x11, 0x05)],
            [0x51, _, 0x00, Bridge, 0x11, 0x00, 0x05, 0x00, 0x00, 0x01, 0x01, 0x04, ..] => [Ack, BridgeAnswer(0x00, 0x01, Battery, 0x00, 0x00)],
            [0x51, _, 0x00, Bridge, 0x11, 0x00, 0x03, 0x00, Battery, 0x01, ..] => [Ack, BridgeAnswer(Battery, 0x01, level!.Value, 0x00, state)],
            _ => [],
        };
        return dongle;
    }

    private static Task<IReadOnlyList<WirelessDevice>> Read(HidProtocolReader reader) => reader.ReadAllAsync(TestContext.Current.CancellationToken);

    [Fact]
    public async Task Reads_the_battery_at_the_indices_the_dongle_reports()
    {
        var dongle = Headset(level: 71);
        var device = Assert.Single(await Read(CreateReader()));

        Assert.Equal("PRO X 2 LIGHTSPEED", device.Name);
        Assert.Equal(DeviceKind.Headphones, device.Kind);
        Assert.Equal(new BatteryState(71, false), device.Battery);
        Assert.False(device.Unconfirmed);
        Assert.Equal(
            ["51050000010003", "510A00021100050000010104", "51080002110003000601"],
            dongle.Requests.Select(Convert.ToHexString));
    }

    [Fact]
    public async Task Charging_state_is_read()
    {
        Headset(level: 40, state: 0x02);
        Assert.Equal(new BatteryState(40, true), Assert.Single(await Read(CreateReader())).Battery);
    }

    [Fact]
    public async Task Headset_off_is_not_listed_and_nothing_more_is_asked()
    {
        var dongle = Headset(level: null);
        Assert.Empty(await Read(CreateReader()));
        Assert.Equal(2, dongle.Requests.Count);
    }

    [Fact]
    public async Task Listener_ignores_own_answers_and_acks_but_reads_again_on_a_headset_event()
    {
        Headset(level: 71);
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);

        _transport.Push(Dongle, Ack);
        _transport.Push(Dongle, BridgeAnswer(Battery, 0x01, 71, 0x00, 0x00));
        _transport.Push(Dongle, BridgeAnswer(0x09, 0x0A, 0x01)); // G HUB asking another feature
        Assert.Empty(_events.OfType<ReaderEvent.RefreshRequested>());

        _transport.Push(Dongle, BridgeAnswer(Battery, 0x00, 70, 0x00, 0x00)); // the headset's own battery event
        Assert.Single(_events.OfType<ReaderEvent.RefreshRequested>());

        _transport.Push(Dongle, Frame(Bridge, 0x00, 0x00, 0x00)); // bridge: headset disconnected
        Assert.Equal(2, _events.OfType<ReaderEvent.RefreshRequested>().Count());
    }
}
