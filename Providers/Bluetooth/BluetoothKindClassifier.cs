using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.Providers.Bluetooth;

/// <summary>Guesses the device kind from Bluetooth metadata, falling back to the name.</summary>
internal static class BluetoothKindClassifier
{
    /// <summary>Bluetooth Classic Class of Device (24 bit).</summary>
    public static DeviceKind FromClassOfDevice(uint cod)
    {
        uint major = (cod >> 8) & 0x1F;
        switch (major)
        {
            case 0x02: return DeviceKind.Phone;
            case 0x04: return DeviceKind.Headphones; // Audio/Video
            case 0x05: // Peripheral
                uint inputType = (cod >> 6) & 0x3; // 01 keyboard, 10 pointing, 11 combo
                uint subType = (cod >> 2) & 0xF;   // 1 joystick, 2 gamepad
                if (subType is 1 or 2) return DeviceKind.Gamepad;
                return inputType switch
                {
                    1 or 3 => DeviceKind.Keyboard,
                    2 => DeviceKind.Mouse,
                    _ => DeviceKind.Unknown,
                };
            default: return DeviceKind.Unknown;
        }
    }

    /// <summary>BLE GAP Appearance (10 bit category, 6 bit subcategory).</summary>
    public static DeviceKind FromAppearance(ushort raw)
    {
        int category = raw >> 6;
        int sub = raw & 0x3F;
        return category switch
        {
            0x001 => DeviceKind.Phone,
            0x00F => sub switch // Human Interface Device
            {
                1 => DeviceKind.Keyboard,
                2 => DeviceKind.Mouse,
                3 or 4 => DeviceKind.Gamepad,
                _ => DeviceKind.Unknown,
            },
            0x021 or 0x025 => DeviceKind.Headphones, // Audio Sink, Wearable Audio Device
            _ => DeviceKind.Unknown,
        };
    }

    public static DeviceKind FromName(string name)
    {
        string n = name.ToLowerInvariant();
        if (n.Contains("mouse") || n.Contains("maus") || n.Contains("mx master") || n.Contains("trackball")) return DeviceKind.Mouse;
        if (n.Contains("keyboard") || n.Contains("tastatur") || n.Contains("keys")) return DeviceKind.Keyboard;
        if (n.Contains("controller") || n.Contains("gamepad") || n.Contains("xbox") || n.Contains("dualsense")) return DeviceKind.Gamepad;
        if (n.Contains("buds") || n.Contains("airpods") || n.Contains("headset") || n.Contains("headphone")
            || n.Contains("wh-") || n.Contains("wf-") || n.Contains("earbud")) return DeviceKind.Headphones;
        return DeviceKind.Unknown;
    }
}
