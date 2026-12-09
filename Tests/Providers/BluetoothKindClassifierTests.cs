using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.Bluetooth;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

public class BluetoothKindClassifierTests
{
    [Theory]
    [InlineData(0x000200u, DeviceKind.Phone)]
    [InlineData(0x240404u, DeviceKind.Headphones)] // audio/video, wearable headset
    [InlineData(0x002540u, DeviceKind.Keyboard)]   // peripheral, keyboard
    [InlineData(0x002580u, DeviceKind.Mouse)]      // peripheral, pointing
    [InlineData(0x0025C0u, DeviceKind.Keyboard)]   // peripheral, combo
    [InlineData(0x002508u, DeviceKind.Gamepad)]    // peripheral, gamepad
    [InlineData(0x002504u, DeviceKind.Gamepad)]    // peripheral, joystick
    [InlineData(0x002500u, DeviceKind.Unknown)]    // peripheral, nothing more
    [InlineData(0x000100u, DeviceKind.Unknown)]    // computer
    [InlineData(0u, DeviceKind.Unknown)]
    public void Class_of_device(uint cod, DeviceKind kind)
    {
        Assert.Equal(kind, BluetoothKindClassifier.FromClassOfDevice(cod));
    }

    [Theory]
    [InlineData(0x03C1, DeviceKind.Keyboard)]
    [InlineData(0x03C2, DeviceKind.Mouse)]
    [InlineData(0x03C3, DeviceKind.Gamepad)] // joystick
    [InlineData(0x03C4, DeviceKind.Gamepad)]
    [InlineData(0x03C0, DeviceKind.Unknown)] // generic HID
    [InlineData(0x0040, DeviceKind.Phone)]
    [InlineData(0x0841, DeviceKind.Headphones)] // audio sink
    [InlineData(0x0941, DeviceKind.Headphones)] // wearable audio device (earbud)
    [InlineData(0x0000, DeviceKind.Unknown)]
    public void Gap_appearance(int appearance, DeviceKind kind)
    {
        Assert.Equal(kind, BluetoothKindClassifier.FromAppearance((ushort)appearance));
    }

    [Theory]
    [InlineData("MX Master 3S", DeviceKind.Mouse)]
    [InlineData("Logitech Maus", DeviceKind.Mouse)]
    [InlineData("Bluetooth MOUSE", DeviceKind.Mouse)]
    [InlineData("Kensington Trackball", DeviceKind.Mouse)]
    [InlineData("MX Keys Mini", DeviceKind.Keyboard)]
    [InlineData("Funk-Tastatur", DeviceKind.Keyboard)]
    [InlineData("Xbox Wireless Controller", DeviceKind.Gamepad)]
    [InlineData("DualSense Wireless Controller", DeviceKind.Gamepad)]
    [InlineData("WH-1000XM5", DeviceKind.Headphones)]
    [InlineData("WF-1000XM4", DeviceKind.Headphones)]
    [InlineData("Galaxy Buds2 Pro", DeviceKind.Headphones)]
    [InlineData("AirPods Pro", DeviceKind.Headphones)]
    [InlineData("JBL Flip 6", DeviceKind.Unknown)]
    [InlineData("", DeviceKind.Unknown)]
    public void Name_fallback(string name, DeviceKind kind)
    {
        Assert.Equal(kind, BluetoothKindClassifier.FromName(name));
    }

    [Fact]
    public void Name_keywords_match_inside_words()
    {
        // Known limitation: "keys" inside another word still counts as a keyboard.
        Assert.Equal(DeviceKind.Keyboard, BluetoothKindClassifier.FromName("Monkeys Speaker"));
    }
}
