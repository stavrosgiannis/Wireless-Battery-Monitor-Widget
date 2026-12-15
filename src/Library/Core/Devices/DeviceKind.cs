namespace Wireless_Battery_Monitor_Widget.Core.Devices;

/// <summary>What kind of device this is, used to pick an icon and to sort the list.</summary>
public enum DeviceKind
{
    Unknown,
    Mouse,
    Keyboard,
    Headphones,
    Gamepad,
    Phone,
}

/// <summary>How the device talks to the PC.</summary>
public enum ConnectionType
{
    BluetoothClassic,
    BluetoothLe,
    /// <summary>Proprietary 2.4 GHz link through a USB receiver (e.g. Logitech LIGHTSPEED).</summary>
    UsbReceiver,
    /// <summary>Headset base station with its own 2.4 GHz link (SteelSeries Arctis Nova Pro).</summary>
    BaseStation,
    /// <summary>Wireless device that is currently plugged in by USB cable (usually to charge).</summary>
    UsbCable,
}
