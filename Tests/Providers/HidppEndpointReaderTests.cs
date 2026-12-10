using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.Logitech;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

/// <summary>Reading the devices behind one HID++ endpoint, and how few requests the empty slots cost.</summary>
public class HidppEndpointReaderTests
{
    private const string Lightspeed = @"\\?\HID#VID_046D&PID_C547&MI_02&Col02#9&aaa&0&0001#{x}";
    private const string Cable = @"\\?\HID#VID_046D&PID_C095&MI_01&Col02#9&bbb&0&0001#{x}";
    private const string Bolt = @"\\?\HID#VID_046D&PID_C548&MI_02&Col02#9&ccc&0&0001#{x}";

    private readonly HidppEndpointReader _reader = new();
    private readonly List<WirelessDevice> _found = [];

    private Task<List<WirelessDevice>> Read(FakeHidppChannel channel) =>
        _reader.ReadAsync(channel, enableNotifications: true, _found.Add, TestContext.Current.CancellationToken);

    private static FakeHidppChannel Receiver(string path = Lightspeed, byte? paired = 1)
    {
        var channel = new FakeHidppChannel(path) { PairedCount = paired };
        channel.Devices[1] = new FakeHidppDevice("G502 X", 80);
        return channel;
    }

    [Fact]
    public async Task Reads_the_device_in_a_receiver_slot()
    {
        var device = Assert.Single(await Read(Receiver()));
        Assert.Equal("G502 X", device.Name);
        Assert.Equal(DeviceKind.Mouse, device.Kind);
        Assert.Equal(ConnectionType.UsbReceiver, device.Connection);
        Assert.Equal("LIGHTSPEED", device.ReceiverName);
        Assert.Equal(80, device.Battery?.Percent);
        Assert.Equal(device, Assert.Single(_found));
    }

    [Fact]
    public async Task Stops_after_every_paired_device_has_answered()
    {
        var channel = Receiver(paired: 1);
        await Read(channel);
        Assert.Equal([1], channel.RequestsPerIndex.Keys.Where(k => k != Hidpp.DirectDeviceIndex));
    }

    [Fact]
    public async Task A_silent_slot_costs_one_request_not_one_per_battery_feature()
    {
        var channel = Receiver(paired: null); // the receiver can't tell: every slot is asked
        await Read(channel);
        for (byte slot = 2; slot <= HidppEndpointReader.MaxReceiverSlots; slot++)
            Assert.Equal(1, channel.RequestsPerIndex[slot]);
    }

    [Fact]
    public async Task A_slot_the_receiver_reports_as_empty_costs_one_request()
    {
        var channel = Receiver(paired: null);
        channel.EmptySlotAnswer = HidppReply.Fail(HidppEndpointReader.ErrorUnknownDevice);
        await Read(channel);
        Assert.Equal(1, channel.RequestsPerIndex[2]);
    }

    [Fact]
    public async Task A_paired_device_that_is_off_does_not_end_the_scan()
    {
        var channel = Receiver(paired: 2);
        channel.Devices[1].Awake = false;
        channel.Devices[3] = new FakeHidppDevice("MX Keys", 40, type: 0);
        var device = Assert.Single(await Read(channel));
        Assert.Equal("MX Keys", device.Name);
        Assert.Equal(DeviceKind.Keyboard, device.Kind);
    }

    [Fact]
    public async Task A_known_device_in_a_later_slot_keeps_its_last_value_while_asleep()
    {
        var channel = Receiver(paired: 2);
        channel.Devices[2] = new FakeHidppDevice("G915", 60, type: 0);
        Assert.Equal(2, (await Read(channel)).Count);

        channel.Devices[2].Awake = false; // only the mouse answers now; the receiver still says 2 paired
        channel.PairedCount = 1;
        var devices = await Read(channel);
        Assert.Equal(60, devices.Single(d => d.Name == "G915").Battery?.Percent);
    }

    [Fact]
    public async Task The_count_is_not_trusted_on_a_Bolt_receiver()
    {
        var channel = Receiver(Bolt, paired: 1);
        channel.Devices[4] = new FakeHidppDevice("MX Master 3S", 70);
        Assert.Equal(2, (await Read(channel)).Count);
    }

    [Fact]
    public async Task A_count_of_zero_asks_every_slot()
    {
        var channel = Receiver(paired: 0);
        Assert.Single(await Read(channel));
        Assert.True(channel.RequestsPerIndex.ContainsKey(HidppEndpointReader.MaxReceiverSlots));
    }

    [Fact]
    public async Task Reads_a_directly_connected_device_without_asking_any_slot()
    {
        var channel = new FakeHidppChannel(Cable, isDirect: true);
        channel.Devices[Hidpp.DirectDeviceIndex] = new FakeHidppDevice("G502 X", 90);
        var device = Assert.Single(await Read(channel));
        Assert.Equal(ConnectionType.UsbCable, device.Connection);
        Assert.Equal([Hidpp.DirectDeviceIndex], channel.RequestsPerIndex.Keys);
    }

    [Fact]
    public async Task A_device_without_a_battery_is_not_listed()
    {
        var channel = new FakeHidppChannel(Cable, isDirect: true);
        channel.Devices[Hidpp.DirectDeviceIndex] = new FakeHidppDevice("G Pro", percent: null, type: 0);
        Assert.Empty(await Read(channel));
        Assert.Empty(_found);
    }

    [Fact]
    public async Task A_device_whose_link_went_down_is_hidden_until_it_answers_again()
    {
        var channel = Receiver();
        Assert.Single(await Read(channel));

        channel.Devices[1].Awake = false;
        _reader.MarkLinkDown(Lightspeed, 1);
        Assert.Empty(await Read(channel));

        channel.Devices[1].Awake = true;
        Assert.Equal(80, Assert.Single(await Read(channel)).Battery?.Percent);
    }

    [Fact]
    public async Task Without_a_link_down_report_a_silent_device_keeps_its_last_value()
    {
        var channel = Receiver();
        await Read(channel);
        channel.Devices[1].Awake = false;
        Assert.Equal(80, Assert.Single(await Read(channel)).Battery?.Percent);
    }

    [Fact]
    public async Task A_link_down_report_for_an_unknown_slot_changes_nothing()
    {
        _reader.MarkLinkDown(Lightspeed, 4);
        Assert.Single(await Read(Receiver()));
    }
}
