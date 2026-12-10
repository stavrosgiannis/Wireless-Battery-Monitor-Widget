using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;
using Wireless_Battery_Monitor_Widget.Providers.SteelSeries;
using Wireless_Battery_Monitor_Widget.Services.Diagnostics;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

public class BatteryQueryTestTests
{
    private const string NovaPro = @"\\?\HID#VID_1038&PID_12E0&MI_04#7&secret&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";
    private const string Nova7 = @"\\?\HID#VID_1038&PID_2202&MI_03#7&secret&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";

    private static byte[] NovaProStatus()
    {
        var r = new byte[64];
        r[0] = 0x06; r[1] = 0xB0; r[6] = 6; r[15] = 0x08;
        return r;
    }

    [Fact]
    public async Task Lists_queries_replies_and_result_per_device_without_paths()
    {
        var transport = new FakeHidTransport();
        transport.Add(NovaPro, 0xFFC0, 0x0001).Answer = request => request is [0x06, 0xB0, ..] ? [NovaProStatus()] : [];

        string text = await BatteryQueryTest.RunAsync(transport, TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(50));

        Assert.Contains("Arctis Nova Pro Wireless · 1038:12E0 · usage FFC0:0001 · steelseries-novapro · verified", text);
        Assert.Contains("sent 06B0", text);
        Assert.Contains("got  06B0", text);
        Assert.Contains("result: 75%", text);
        Assert.DoesNotContain("secret", text);
    }

    [Fact]
    public async Task A_silent_device_is_reported_as_no_reading()
    {
        var transport = new FakeHidTransport();
        var nova7 = SteelSeriesDevices.Table.First(d => d.ProductId == 0x2202);
        transport.Add(Nova7, nova7.UsagePage, nova7.Usage);

        string text = await BatteryQueryTest.RunAsync(transport, TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(50));

        Assert.Contains("· untested", text);
        Assert.Contains("result: no reading", text);
    }

    [Fact]
    public async Task Says_so_when_nothing_is_connected() =>
        Assert.Contains("no device of the device tables is connected",
            await BatteryQueryTest.RunAsync(new FakeHidTransport(), TestContext.Current.CancellationToken));

    [Fact]
    public async Task Untested_models_are_marked_unconfirmed_and_verified_ones_not()
    {
        var transport = new FakeHidTransport();
        transport.Add(NovaPro, 0xFFC0, 0x0001).Answer = request => request is [0x06, 0xB0, ..] ? [NovaProStatus()] : [];
        var reader = new HidProtocolReader(new ProviderInfo("t", "t", ProviderCapabilities.None),
            SteelSeriesDevices.Table, SteelSeriesDevices.Protocols, transport, TimeSpan.FromMinutes(1));
        Assert.False(Assert.Single(await reader.ReadAllAsync(TestContext.Current.CancellationToken)).Unconfirmed);

        var untested = SteelSeriesDevices.Table.Select(d => d with { Support = SupportLevel.Untested }).ToList();
        reader = new HidProtocolReader(new ProviderInfo("t", "t", ProviderCapabilities.None),
            untested, SteelSeriesDevices.Protocols, transport, TimeSpan.FromMinutes(1));
        Assert.True(Assert.Single(await reader.ReadAllAsync(TestContext.Current.CancellationToken)).Unconfirmed);
    }
}
