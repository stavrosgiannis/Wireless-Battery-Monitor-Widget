using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

/// <summary>Corsair Bragi through the shared reader: the receiver names the device behind it.</summary>
public class CorsairBragiReaderTests
{
    /// <summary>An input report as Windows reads it: report id 0, then 64 bytes.</summary>
    private static byte[] Report(params byte[] start)
    {
        var report = new byte[65];
        start.CopyTo(report, 0);
        return report;
    }

    private const string Receiver = @"\\?\HID#VID_1B1C&PID_1BA6&MI_01&Col02#8&aaa&0&0001#{4d1e55b2-f16f-11cf-88cb-001111000030}";

    [Fact]
    public async Task Names_the_device_behind_a_generic_receiver_and_ignores_its_own_replies()
    {
        var transport = new FakeHidTransport();
        var receiver = transport.Add(Receiver, 0xFF42, 0x0001);
        receiver.Answer = request => request switch
        {
            [0x00, 0x09, 0x02, 0x12] => [Report(0x00, 0x09, 0x02, 0x00, 0xB6, 0x1B)],
            [0x00, 0x09, 0x02, 0x0F] => [Report(0x00, 0x09, 0x02, 0x00, 0x84, 0x03)], // 900
            [0x00, 0x09, 0x02, 0x10] => [Report(0x00, 0x09, 0x02, 0x00, 0x02, 0x00)],
            _ => [],
        };
        var reader = new HidProtocolReader(new ProviderInfo("corsair", "Corsair", ProviderCapabilities.ChargingState),
            Wireless_Battery_Monitor_Widget.Providers.Corsair.CorsairDevices.Table,
            Wireless_Battery_Monitor_Widget.Providers.Corsair.CorsairDevices.Protocols, transport, TimeSpan.FromSeconds(60));
        var events = new List<ReaderEvent>();
        reader.Changed += (_, e) => events.Add(e);
        reader.StartWatching();

        var device = Assert.Single(await reader.ReadAllAsync(TestContext.Current.CancellationToken));
        Assert.Equal("Corsair K70 PRO MINI Wireless", device.Name);
        Assert.Equal(DeviceKind.Keyboard, device.Kind);
        Assert.Equal(new BatteryState(90, false), device.Battery);

        // The listener sees the same replies (another program's queries): no read storm.
        transport.Push(Receiver, Report(0x00, 0x09, 0x02, 0x00, 0x84, 0x03));
        transport.Push(Receiver, Report(0x00, 0x09, 0x01, 0x36, 0x02)); // a notification
        Assert.Empty(events);
    }
}
