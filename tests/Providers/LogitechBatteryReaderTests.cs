using Microsoft.Extensions.Time.Testing;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Providers.Logitech;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;
using static Wireless_Battery_Monitor_Widget.Tests.Fakes.FakeHidppWire;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

/// <summary>
/// The whole HID++ reader on <see cref="FakeHidTransport"/>: finding and pairing the collections, the real
/// <see cref="HidppChannel"/> on fake connections, the listeners and the events they raise.
/// </summary>
public class LogitechBatteryReaderTests
{
    private const string Guid = "{4d1e55b2-f16f-11cf-88cb-001111000030}";
    private const string ReceiverLong = @"\\?\HID#VID_046D&PID_C547&MI_02&Col02#9&aaa&0&0001#" + Guid;
    private const string ReceiverShort = @"\\?\HID#VID_046D&PID_C547&MI_02&Col01#9&aaa&0&0000#" + Guid;
    private const string OtherInterface = @"\\?\HID#VID_046D&PID_C547&MI_01&Col02#9&abc&0&0001#" + Guid;
    private const string CableLong = @"\\?\HID#VID_046D&PID_C095&MI_01&Col02#9&bbb&0&0001#" + Guid;
    private const string CableShort = @"\\?\HID#VID_046D&PID_C095&MI_01&Col01#9&bbb&0&0000#" + Guid;
    private const string BlePrefix = @"\\?\HID#{00001812-0000-1000-8000-00805f9b34fb}_Dev_VID&02046d_PID&b034_REV&0007_d2f3a1b4c5e6";
    private const string BleLong = BlePrefix + "&Col03#9&1a2b3c4d&0&0002#" + Guid;
    private const string BleOther = BlePrefix + "&Col04#9&1a2b3c4d&0&0003#" + Guid;
    private const string UsbHeadsetOnBleUsage = @"\\?\HID#VID_046D&PID_0AF7&MI_03&Col01#8&ddd&0&0000#" + Guid;

    private const byte Slot = 1;
    private const byte HidppEventBattery = 0; // event 0 of Unified Battery: same payload as getStatus

    /// <summary>HID++ 1.0 "resource error": what a receiver answers for a paired device it can't reach.</summary>
    private static readonly HidppReply Unreachable = HidppReply.Fail(0x09);

    private readonly FakeHidTransport _transport = new();
    private readonly FakeTimeProvider _time = new();
    private readonly List<ReaderEvent> _events = [];

    private LogitechBatteryReader CreateReader()
    {
        var reader = new LogitechBatteryReader(_transport);
        reader.Changed += (_, e) => _events.Add(e);
        return reader;
    }

    /// <summary>A LIGHTSPEED receiver with a G502 X in slot 1; it answers <see cref="Unreachable"/> for any other slot.</summary>
    private (FakeHidCollection Long, FakeHidCollection Short, FakeHidppChannel Endpoint) Receiver(string name = "G502 X", int percent = 80)
    {
        var endpoint = new FakeHidppChannel(ReceiverLong) { PairedCount = 1, EmptySlotAnswer = Unreachable };
        endpoint.Devices[Slot] = new FakeHidppDevice(name, percent);
        var (longCollection, shortCollection) = Attach(_transport, endpoint, ReceiverLong, ReceiverShort);
        return (longCollection, shortCollection!, endpoint);
    }

    private FakeHidCollection CableDevice(string name, int percent)
    {
        var endpoint = new FakeHidppChannel(CableLong, isDirect: true);
        endpoint.Devices[Hidpp.DirectDeviceIndex] = new FakeHidppDevice(name, percent);
        return Attach(_transport, endpoint, CableLong, CableShort).Long;
    }

    private static Task<IReadOnlyList<WirelessDevice>> Read(LogitechBatteryReader reader) =>
        reader.ReadAllAsync(TestContext.Current.CancellationToken);

    private static string MouseId => HidppEndpointReader.DeviceKey(ReceiverLong, Slot);

    private static byte[] BatteryEvent(int percent) =>
        FeatureEvent(Slot, FakeHidppChannel.UnifiedBatteryIndex, HidppEventBattery, (byte)percent, 0, 0, 0);

    /// <summary>Reads run on the thread pool (the provider starts them from its timers): wait for the outcome.</summary>
    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("Timed out waiting for the reader.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    // ---- pairing the long and the short collection of an interface ----

    [Theory]
    [InlineData(ReceiverLong, ReceiverShort, true)]
    [InlineData(CableLong, CableShort, true)]
    [InlineData(ReceiverLong, CableShort, false)]    // another device
    [InlineData(OtherInterface, ReceiverShort, false)] // another interface of the same receiver
    [InlineData(BleLong, BleOther, true)]            // two collections of one Bluetooth device
    [InlineData(BleLong, ReceiverShort, false)]
    public void Pairs_collections_of_the_same_interface(string a, string b, bool same)
    {
        Assert.Equal(same, LogitechBatteryReader.IsSameInterface(a, b));
        Assert.Equal(same, LogitechBatteryReader.IsSameInterface(b.ToLowerInvariant(), a)); // paths differ in case
    }

    [Fact]
    public async Task Register_requests_go_to_the_short_collection_of_the_same_interface()
    {
        var (_, receiverShort, _) = Receiver();
        var decoy = _transport.Add(@"\\?\HID#VID_046D&PID_C547&MI_02&Col01#9&zzz&0&0000#" + Guid, UsagePage, ShortUsage);

        await Read(CreateReader());

        Assert.Contains(receiverShort.Requests,
            r => r is [0x10, Hidpp.DirectDeviceIndex, Hidpp.GetRegister, HidppEndpointReader.RegisterConnectionState, ..]);
        Assert.Empty(decoy.Requests);
        Assert.Empty(decoy.OpenModes);
    }

    // ---- reading ----

    [Fact]
    public async Task Reads_the_mouse_behind_a_receiver_through_the_transport()
    {
        var (receiver, receiverShort, _) = Receiver(percent: 80);
        var found = new List<WirelessDevice>();

        var devices = await CreateReader().ReadAllAsync(found.Add, TestContext.Current.CancellationToken);

        var mouse = Assert.Single(devices);
        Assert.Equal(MouseId, mouse.Id);
        Assert.Equal("G502 X", mouse.Name);
        Assert.Equal(DeviceKind.Mouse, mouse.Kind);
        Assert.Equal(ConnectionType.UsbReceiver, mouse.Connection);
        Assert.Equal("LIGHTSPEED", mouse.ReceiverName);
        Assert.Equal(new BatteryState(80, false), mouse.Battery);
        Assert.Equal(mouse, Assert.Single(found));
        Assert.Equal(1, Pings(receiver));
        Assert.Equal(0, receiver.OpenConnections + receiverShort.OpenConnections); // closed after the read
    }

    [Fact]
    public async Task Reads_a_Bluetooth_device_and_skips_USB_collections_with_the_same_usage()
    {
        var endpoint = new FakeHidppChannel(BleLong, isDirect: true);
        endpoint.Devices[Hidpp.DirectDeviceIndex] = new FakeHidppDevice("MX Master 3S", 55);
        AttachBle(_transport, endpoint, BleLong);
        var headset = _transport.Add(UsbHeadsetOnBleUsage, BleUsagePage, BleUsage); // a USB G headset: not HID++ long reports

        var device = Assert.Single(await Read(CreateReader()));

        Assert.Equal("MX Master 3S", device.Name);
        Assert.Equal(ConnectionType.BluetoothLe, device.Connection);
        Assert.Equal(55, device.Battery?.Percent);
        Assert.Empty(headset.OpenModes);
    }

    [Fact]
    public async Task An_endpoint_that_cannot_be_opened_is_skipped()
    {
        var (receiver, _, _) = Receiver();
        receiver.CanOpen = false;
        CableDevice("G915", 40);

        var device = Assert.Single(await Read(CreateReader()));

        Assert.Equal("G915", device.Name);
    }

    [Fact]
    public async Task An_endpoint_that_fails_to_write_is_skipped()
    {
        var (receiver, _, _) = Receiver();
        receiver.WriteFailure = new IOException("unplugged");
        CableDevice("G915", 40);

        var device = Assert.Single(await Read(CreateReader()));

        Assert.Equal("G915", device.Name);
    }

    [Fact]
    public async Task A_device_on_cable_hides_its_receiver_slot()
    {
        Receiver(name: "G502 X", percent: 80);
        CableDevice("G502 X", 81);

        var device = Assert.Single(await Read(CreateReader()));

        Assert.Equal(ConnectionType.UsbCable, device.Connection);
        Assert.Equal(81, device.Battery?.Percent);
    }

    [Fact]
    public async Task Different_devices_on_cable_and_receiver_are_both_shown()
    {
        Receiver(name: "G502 X");
        CableDevice("G915", 40);

        var devices = await Read(CreateReader());

        Assert.Equal(["G502 X", "G915"], devices.Select(d => d.Name).Order());
    }

    // ---- events ----

    [Fact]
    public async Task Listens_and_enables_receiver_notifications_only_while_watching()
    {
        var (_, receiverShort, _) = Receiver();
        var reader = CreateReader();
        bool IsSetNotifications(byte[] r) => r is [0x10, _, Hidpp.SetRegister, HidppEndpointReader.RegisterNotifications, ..];

        await Read(reader);
        Assert.Empty(_transport.Listeners);
        Assert.DoesNotContain(receiverShort.Requests, IsSetNotifications);

        reader.StartWatching();
        await Read(reader);
        Assert.Equal([ReceiverLong, ReceiverShort], _transport.Listeners.Select(l => l.Path).Order(StringComparer.Ordinal).Reverse());
        Assert.Contains(receiverShort.Requests, IsSetNotifications);
        Assert.Equal(1, _transport.WatchCount);

        reader.StopWatching();
        Assert.All(_transport.Listeners, l => Assert.True(l.Disposed));
        Assert.Equal(0, _transport.WatchCount);
    }

    [Fact]
    public void Arrival_or_removal_requests_a_read()
    {
        var reader = CreateReader();
        reader.StartWatching();

        _transport.Arrive(ReceiverLong, UsagePage, LongUsage);
        _transport.Remove(ReceiverLong);

        Assert.Equal(2, _events.Count);
        Assert.All(_events, e => Assert.Equal(LogitechBatteryReader.HidChangeDelay,
            Assert.IsType<ReaderEvent.RefreshRequested>(e).Delay));
    }

    [Fact]
    public async Task A_lost_endpoint_requests_a_read()
    {
        Receiver();
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);

        _transport.Listeners.First(l => l.Path == ReceiverShort).End();

        var e = Assert.IsType<ReaderEvent.RefreshRequested>(Assert.Single(_events));
        Assert.Equal(LogitechBatteryReader.HidChangeDelay, e.Delay);
        Assert.All(_transport.Listeners, l => Assert.True(l.Disposed)); // the other handle of the endpoint too
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Link_notifications_request_a_read_after_their_delay(bool connected)
    {
        Receiver();
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);

        _transport.Push(ReceiverShort, LinkChanged(Slot, connected));

        var e = Assert.IsType<ReaderEvent.RefreshRequested>(Assert.Single(_events));
        Assert.Equal(connected ? LogitechBatteryReader.LinkUpDelay : LogitechBatteryReader.LinkDownDelay, e.Delay);
    }

    [Fact]
    public async Task A_battery_broadcast_updates_the_device_without_a_request()
    {
        var (receiver, _, _) = Receiver(percent: 80);
        var reader = CreateReader();
        reader.StartWatching();
        var mouse = Assert.Single(await Read(reader));
        int requests = receiver.Requests.Count;

        _transport.Push(ReceiverLong, BatteryEvent(75));

        var update = Assert.IsType<ReaderEvent.DeviceUpdated>(Assert.Single(_events));
        Assert.Equal(MouseId, update.DeviceId);
        Assert.Equal(new BatteryState(75, false), update.Update(mouse).Battery);
        Assert.Equal(requests, receiver.Requests.Count);
    }

    [Fact]
    public async Task Battery_broadcasts_of_unknown_features_and_answers_are_ignored()
    {
        Receiver();
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);

        _transport.Push(ReceiverLong, FeatureEvent(Slot, 0x07, HidppEventBattery, 50)); // not the battery feature
        _transport.Push(ReceiverLong, FeatureEvent(2, FakeHidppChannel.UnifiedBatteryIndex, HidppEventBattery, 50)); // unknown slot
        var answer = BatteryEvent(50);
        answer[3] |= 0x01; // software id set: someone's answer, not a broadcast
        _transport.Push(ReceiverLong, answer);

        Assert.Empty(_events);
    }

    [Fact]
    public async Task A_battery_broadcast_of_a_slot_shown_as_its_cable_entry_is_not_raised()
    {
        Receiver(name: "G502 X");
        CableDevice("G502 X", 81);
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);

        _transport.Push(ReceiverLong, BatteryEvent(60));

        Assert.Empty(_events);
    }

    // ---- link down: the device is hidden until it answers again ----

    [Fact]
    public async Task A_device_whose_link_went_down_is_hidden_until_it_answers_again()
    {
        var (_, _, endpoint) = Receiver(percent: 80);
        var reader = CreateReader();
        reader.StartWatching();
        await Read(reader);

        // Asleep, the receiver answering for it: still shown with its last value.
        var mouse = endpoint.Devices[Slot];
        endpoint.Devices.Remove(Slot);
        Assert.Equal(80, Assert.Single(await Read(reader)).Battery?.Percent);

        // The receiver reports its link down: hidden, although the receiver still answers for the slot.
        _transport.Push(ReceiverShort, LinkChanged(Slot, connected: false));
        Assert.Empty(await Read(reader));
        Assert.Empty(await Read(reader));

        // Switched on again: shown at once with its new value.
        mouse.Percent = 70;
        endpoint.Devices[Slot] = mouse;
        Assert.Equal(70, Assert.Single(await Read(reader)).Battery?.Percent);
    }

    [Fact]
    public async Task Link_notifications_lead_to_one_debounced_read_through_the_provider()
    {
        var (receiver, _, endpoint) = Receiver(percent: 80);
        using var provider = new ReaderBatteryProvider(new LogitechBatteryReader(_transport), null, _time);
        provider.Start();
        _time.Advance(TimeSpan.Zero);
        await WaitUntil(() => provider.Devices.Count == 1 && _transport.Listeners.Count == 2);
        Assert.Equal(1, Pings(receiver));

        // Switched off: two link-down reports in a row are merged into one read after the last.
        var mouse = endpoint.Devices[Slot];
        endpoint.Devices.Remove(Slot);
        _transport.Push(ReceiverShort, LinkChanged(Slot, connected: false));
        _time.Advance(TimeSpan.FromMilliseconds(200));
        _transport.Push(ReceiverShort, LinkChanged(Slot, connected: false));
        _time.Advance(LogitechBatteryReader.LinkDownDelay - TimeSpan.FromMilliseconds(1));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal(1, Pings(receiver));
        Assert.Single(provider.Devices);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        await WaitUntil(() => provider.Devices.Count == 0);
        Assert.Equal(2, Pings(receiver));

        // Switched on: read after the longer link-up delay (the device needs a moment to answer).
        endpoint.Devices[Slot] = mouse;
        _transport.Push(ReceiverShort, LinkChanged(Slot, connected: true));
        _time.Advance(LogitechBatteryReader.LinkUpDelay - TimeSpan.FromMilliseconds(1));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal(2, Pings(receiver));

        _time.Advance(TimeSpan.FromMilliseconds(1));
        await WaitUntil(() => provider.Devices.Count == 1);
        Assert.Equal(3, Pings(receiver));
        Assert.Equal(MouseId, provider.Devices[0].Id);
    }
}
