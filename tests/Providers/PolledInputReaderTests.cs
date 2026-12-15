using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

/// <summary>Polled input reports through the shared reader (Audeze Maxwell).</summary>
public class PolledInputReaderTests
{
    private const string Dongle = @"\\?\HID#VID_3329&PID_4B19&MI_03#8&aaa&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";

    private static byte[] Report(params byte[] message)
    {
        var r = new byte[63];
        r[0] = 0x07; r[1] = (byte)message.Length; r[2] = 0x80;
        message.CopyTo(r, 3);
        return r;
    }

    private static HidProtocolReader Reader(FakeHidTransport transport) =>
        new(new ProviderInfo("audeze", "Audeze", ProviderCapabilities.None),
            Wireless_Battery_Monitor_Widget.Providers.Audeze.AudezeDevices.Table,
            Wireless_Battery_Monitor_Widget.Providers.Audeze.AudezeDevices.Protocols, transport, TimeSpan.FromMinutes(1));

    [Fact]
    public async Task Skips_the_acknowledgement_and_reads_the_result()
    {
        var transport = new FakeHidTransport();
        var dongle = transport.Add(Dongle, 0xFF13, 0x0001);
        dongle.Answer = _ => [Report(0x05, 0x5B, 0x03, 0x00, 0xD6, 0x0C, 0x00), Report(0x05, 0x5D, 0x05, 0x00, 0xD6, 0x0C, 0x00, 0x00, 0x42)];

        var device = Assert.Single(await Reader(transport).ReadAllAsync(TestContext.Current.CancellationToken));
        Assert.Equal(new BatteryState(66, null), device.Battery);
        Assert.Single(dongle.Requests);
    }

    [Fact]
    public async Task A_switched_off_headset_gives_no_reading()
    {
        var transport = new FakeHidTransport();
        transport.Add(Dongle, 0xFF13, 0x0001);
        Assert.Empty(await Reader(transport).ReadAllAsync(TestContext.Current.CancellationToken));
    }
}
