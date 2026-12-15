using Microsoft.Extensions.Time.Testing;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;
using Wireless_Battery_Monitor_Widget.Providers.Razer;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

/// <summary>The feature report path of the shared reader, with the Razer table (DeathAdder V3 Pro: 31 ms reply delay).</summary>
public class RazerReaderTests
{
    private const string Dongle = @"\\?\HID#VID_1532&PID_00B7&MI_00#7&aaa&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";
    private const string Cable = @"\\?\HID#VID_1532&PID_00B6&MI_00#7&bbb&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";

    private readonly FakeHidTransport _transport = new();
    private readonly FakeTimeProvider _time = new();

    private HidProtocolReader CreateReader() =>
        new(new ProviderInfo("razer", "Razer", ProviderCapabilities.ChargingState),
            RazerDevices.Table, RazerDevices.Protocols, _transport, TimeSpan.FromSeconds(60), time: _time);

    /// <summary>A reply as GetFeature hands it out: report id 0, then the 90-byte report.</summary>
    private static byte[] Reply(byte[] request, byte status, byte value)
    {
        var report = request[1..];
        report[0] = status;
        report[9] = value;
        report[88] = RazerProtocol.Checksum(report);
        return [0x00, .. report];
    }

    private FakeHidCollection Mouse(string path, Func<byte, byte> status, byte level = 0x80, byte charging = 0)
    {
        var mouse = _transport.Add(path, 0x0001, 0x0002);
        mouse.FeatureAnswer = request => Reply(request, status(request[8]), request[8] == RazerProtocol.GetBattery ? level : charging);
        return mouse;
    }

    /// <summary>
    /// Reads, letting fake time pass for the reply and retry delays until the read is done. Feature queries have
    /// no reply timeout, so moving time on faster than the reader runs changes nothing but the waiting.
    /// </summary>
    private async Task<IReadOnlyList<WirelessDevice>> Read(HidProtocolReader reader)
    {
        var read = reader.ReadAllAsync(TestContext.Current.CancellationToken);
        for (int i = 0; i < 10_000 && !read.IsCompleted; i++)
        {
            _time.Advance(TimeSpan.FromMilliseconds(100));
            await Task.Yield();
        }
        return await read.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Reads_level_and_charging_through_feature_reports_only()
    {
        var mouse = Mouse(Dongle, _ => 0x02, level: 0xFF, charging: 1);
        var device = Assert.Single(await Read(CreateReader()));

        Assert.Equal("Razer DeathAdder V3 Pro", device.Name);
        Assert.Equal(DeviceKind.Mouse, device.Kind);
        Assert.Equal(ConnectionType.UsbReceiver, device.Connection);
        Assert.Equal(new BatteryState(100, true), device.Battery);
        Assert.Equal([HidOpenMode.FeaturesOnly], mouse.OpenModes);
        Assert.Equal([RazerProtocol.GetBattery, RazerProtocol.GetCharging], mouse.Requests.Select(r => r[8]));
        Assert.Equal(RazerProtocol.Request(0x1F, RazerProtocol.GetBattery), mouse.Requests[0]);
    }

    [Fact]
    public async Task Asks_again_while_the_mouse_is_busy()
    {
        int calls = 0;
        var mouse = Mouse(Dongle, _ => ++calls <= 2 ? (byte)0x01 : (byte)0x02, level: 0x80);
        var device = Assert.Single(await Read(CreateReader()));

        Assert.Equal(50, device.Battery!.Percent);
        Assert.Equal(4, mouse.Requests.Count); // busy, busy, battery, charging
    }

    [Fact]
    public async Task A_garbled_reply_is_not_taken_as_a_reading()
    {
        var mouse = _transport.Add(Dongle, 0x0001, 0x0002);
        mouse.FeatureAnswer = request => { var r = Reply(request, 0x02, 0x80); r[89] ^= 0xFF; return r; };

        Assert.Empty(await Read(CreateReader()));
        Assert.Equal(5, mouse.Requests.Count);
    }

    [Fact]
    public async Task A_sleeping_mouse_keeps_its_last_reading_while_the_dongle_is_present()
    {
        bool asleep = false;
        Mouse(Dongle, _ => asleep ? (byte)0x04 : (byte)0x02, level: 0x80);
        var reader = CreateReader();
        var awake = Assert.Single(await Read(reader));

        asleep = true;
        Assert.Equal(awake, Assert.Single(await Read(reader)));

        _transport.Remove(Dongle);
        Assert.Empty(await Read(reader));
    }

    [Fact]
    public async Task Unsupported_charging_leaves_the_state_unknown()
    {
        Mouse(Dongle, command => command == RazerProtocol.GetCharging ? (byte)0x05 : (byte)0x02, level: 0x80);
        Assert.Null(Assert.Single(await Read(CreateReader())).Battery!.IsCharging);
    }

    [Fact]
    public async Task The_mouse_on_its_cable_hides_the_same_mouse_behind_the_dongle()
    {
        Mouse(Dongle, _ => 0x02, level: 0x40);
        Mouse(Cable, _ => 0x02, level: 0x80, charging: 1);
        var device = Assert.Single(await Read(CreateReader()));

        Assert.Equal(ConnectionType.UsbCable, device.Connection);
        Assert.Equal(new BatteryState(50, true), device.Battery);
    }

    [Fact]
    public async Task Feature_only_devices_get_no_listener()
    {
        Mouse(Dongle, _ => 0x02);
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);
        Assert.Empty(_transport.Listeners);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(128, 50)]
    [InlineData(254, 100)]
    [InlineData(255, 100)]
    public void Raw_level_rounds_to_percent(byte raw, int percent) => Assert.Equal(percent, RazerProtocol.Percent(raw));
}
