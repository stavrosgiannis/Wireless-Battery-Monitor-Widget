using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;
using Wireless_Battery_Monitor_Widget.Providers.PlayStation;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

/// <summary>PlayStation controllers through the shared reader: streamed reports are only read, never written to.</summary>
public class PlayStationReaderTests
{
    private const string DualSenseUsb = @"\\?\HID#VID_054C&PID_0CE6&MI_03#8&aaa&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";
    private const string DualSenseBt = @"\\?\HID#{00001124-0000-1000-8000-00805f9b34fb}_VID&0002054c_PID&0ce6#9&bbb&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";
    private const string Ds4Bt = @"\\?\HID#{00001124-0000-1000-8000-00805f9b34fb}_VID&0002054c_PID&09cc#9&ccc&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";

    private readonly FakeHidTransport _transport = new();

    private HidProtocolReader CreateReader() => new(new ProviderInfo("playstation", "PlayStation", ProviderCapabilities.ChargingState),
        PlayStationDevices.Table, PlayStationDevices.Protocols, _transport, TimeSpan.FromSeconds(30),
        replyTimeout: TimeSpan.FromMilliseconds(50));

    private static byte[] Report(byte id, int offset, byte value, int length = 64)
    {
        var r = new byte[length];
        r[0] = id;
        r[offset] = value;
        return r;
    }

    [Fact]
    public async Task Reads_the_streamed_report_without_sending_anything()
    {
        var pad = _transport.Add(DualSenseUsb, 0x0001, 0x0005);
        pad.Stream.Add(Report(0x01, 53, 0x17));

        var device = Assert.Single(await CreateReader().ReadAllAsync(TestContext.Current.CancellationToken));

        Assert.Equal("DualSense Wireless Controller", device.Name);
        Assert.Equal(DeviceKind.Gamepad, device.Kind);
        Assert.Equal(ConnectionType.UsbCable, device.Connection);
        Assert.Equal(new BatteryState(75, true), device.Battery);
        Assert.True(device.Unconfirmed);
        Assert.Empty(pad.Requests);
        Assert.Equal(HidOpenMode.ReadWrite, Assert.Single(pad.OpenModes));
    }

    [Fact]
    public async Task Skips_reports_without_the_layouts_report_id()
    {
        var pad = _transport.Add(DualSenseBt, 0x0001, 0x0005);
        pad.Stream.Add(Report(0x05, 54, 0x01));
        pad.Stream.Add(Report(0x31, 54, 0x06, 78));

        var device = Assert.Single(await CreateReader().ReadAllAsync(TestContext.Current.CancellationToken));

        Assert.Equal(ConnectionType.BluetoothClassic, device.Connection);
        Assert.Equal(new BatteryState(65, false), device.Battery);
    }

    [Fact]
    public async Task A_dualshock_4_over_bluetooth_takes_the_name_windows_shows()
    {
        _transport.Add(Ds4Bt, 0x0001, 0x0005).Stream.Add(Report(0x11, 32, 0x08, 78));

        var device = Assert.Single(await CreateReader().ReadAllAsync(TestContext.Current.CancellationToken));

        Assert.Equal("Wireless Controller", device.Name);
        Assert.Equal(new BatteryState(85, false), device.Battery);
    }

    [Fact]
    public async Task A_silent_controller_keeps_its_last_reading_while_present()
    {
        var pad = _transport.Add(DualSenseUsb, 0x0001, 0x0005);
        pad.Stream.Add(Report(0x01, 53, 0x05));
        var reader = CreateReader();
        Assert.Single(await reader.ReadAllAsync(TestContext.Current.CancellationToken));

        pad.Stream.Clear();
        var device = Assert.Single(await reader.ReadAllAsync(TestContext.Current.CancellationToken));
        Assert.Equal(new BatteryState(55, false), device.Battery);

        _transport.Remove(DualSenseUsb);
        Assert.Empty(await reader.ReadAllAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Opens_no_listener_on_a_controller()
    {
        _transport.Add(DualSenseUsb, 0x0001, 0x0005).Stream.Add(Report(0x01, 53, 0x05));
        var reader = CreateReader();
        reader.StartWatching();

        await reader.ReadAllAsync(TestContext.Current.CancellationToken);

        Assert.Empty(_transport.Listeners);
        Assert.Equal(1, _transport.WatchCount);
        reader.StopWatching();
    }

    [Theory]
    [InlineData(0x00, 5, false)]
    [InlineData(0x09, 95, false)]
    [InlineData(0x0A, 100, false)]
    [InlineData(0x13, 35, true)]
    [InlineData(0x2A, 100, false)]
    public void Decodes_the_dualsense_battery_byte(byte value, int percent, bool charging) =>
        Assert.Equal(new BatteryState(percent, charging), PlayStationControllerProtocol.DualSense(value));

    [Theory]
    [InlineData(0x00, 0, false)]
    [InlineData(0x01, 1, false)]
    [InlineData(0x05, 100, false)]
    [InlineData(0x09, 100, false)]
    [InlineData(0xEE, 100, true)]
    public void Decodes_the_dualshock_3_battery_byte(byte value, int percent, bool charging) =>
        Assert.Equal(new BatteryState(percent, charging), PlayStationControllerProtocol.DualShock3(value));
}
