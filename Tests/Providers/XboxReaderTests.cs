using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.Xbox;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

/// <summary>The XInput reader against a fake XInput: which slots become devices, with which name and level.</summary>
public class XboxReaderTests
{
    private sealed class FakeXInput : IXInput
    {
        public Dictionary<int, (XInputPad Pad, XInputBattery? Battery)> Slots { get; } = [];

        public XInputPad? GetPad(int userIndex) => Slots.TryGetValue(userIndex, out var s) ? s.Pad : null;

        public XInputBattery? GetBattery(int userIndex) => Slots.TryGetValue(userIndex, out var s) ? s.Battery : null;
    }

    private readonly FakeXInput _xinput = new();

    private Task<IReadOnlyList<WirelessDevice>> Read() => new XboxBatteryReader(_xinput).ReadAllAsync(TestContext.Current.CancellationToken);

    [Fact]
    public async Task Empty_slots_give_no_devices() => Assert.Empty(await Read());

    [Fact]
    public async Task A_series_controller_on_the_wireless_adapter()
    {
        _xinput.Slots[1] = (new XInputPad(1, true, 0x045E, 0x0B12), new XInputBattery(3, 2));

        var device = Assert.Single(await Read());

        Assert.Equal("xinput:1", device.Id);
        Assert.Equal("Xbox Wireless Controller", device.Name);
        Assert.Equal(DeviceKind.Gamepad, device.Kind);
        Assert.Equal(ConnectionType.UsbReceiver, device.Connection);
        Assert.Equal("Xbox Wireless Adapter", device.ReceiverName);
        Assert.Equal(new BatteryState(60, null), device.Battery);
        Assert.True(device.Unconfirmed);
    }

    [Fact]
    public async Task An_xbox_360_controller_on_its_receiver()
    {
        _xinput.Slots[0] = (new XInputPad(1, true, 0x045E, 0x0719), new XInputBattery(2, 1));

        var device = Assert.Single(await Read());

        Assert.Equal("Xbox 360 Wireless Controller", device.Name);
        Assert.Equal("Xbox 360 Wireless Receiver", device.ReceiverName);
        Assert.Equal(25, device.Battery?.Percent);
    }

    [Fact]
    public async Task Wired_and_disconnected_controllers_are_left_out()
    {
        _xinput.Slots[0] = (new XInputPad(1, false, 0x045E, 0x028E), new XInputBattery(1, 0));
        _xinput.Slots[2] = (new XInputPad(1, true, 0x045E, 0x0B12), new XInputBattery(0, 0));
        _xinput.Slots[3] = (new XInputPad(1, false, 0, 0), null);

        Assert.Empty(await Read());
    }

    [Fact]
    public async Task A_bluetooth_controller_gets_the_bluetooth_name_so_both_entries_merge()
    {
        _xinput.Slots[0] = (new XInputPad(1, true, 0x045E, 0x0B13), new XInputBattery(3, 3));

        var device = Assert.Single(await Read());

        Assert.Equal("Xbox Wireless Controller", device.Name);
        Assert.Equal(ConnectionType.BluetoothLe, device.Connection);
        Assert.Null(device.ReceiverName);
        Assert.Equal(100, device.Battery?.Percent);
    }

    [Fact]
    public async Task Without_ids_a_wireless_controller_gets_a_generic_name_and_unknown_level_stays_unknown()
    {
        _xinput.Slots[0] = (new XInputPad(1, true, 0, 0), null);

        var device = Assert.Single(await Read());

        Assert.Equal("Xbox Wireless Controller", device.Name);
        Assert.Null(device.Battery);
        Assert.Null(device.ReceiverName);
    }

    [Theory]
    [InlineData(0x0B00, "Xbox Elite Wireless Controller Series 2")]
    [InlineData(0x02E3, "Xbox Elite Wireless Controller")]
    [InlineData(0x0B0A, "Xbox Adaptive Controller")]
    [InlineData(0x02EA, "Xbox Wireless Controller")]
    public void Names_the_model_by_its_product_id(ushort productId, string name) =>
        Assert.Equal(name, XboxBatteryReader.NameOf(new XInputPad(1, true, 0x045E, productId)));

    [Fact]
    public void A_third_party_pad_is_not_called_xbox() =>
        Assert.Equal("Controller (XInput)", XboxBatteryReader.NameOf(new XInputPad(1, true, 0x0E6F, 0x0001)));
}
