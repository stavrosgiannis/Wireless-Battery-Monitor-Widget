using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.UI;

/// <summary>Segoe Fluent Icons code points shared by the flyout and the taskbar pill.</summary>
internal static class Glyphs
{
    public static string ForDevice(DeviceKind kind) => kind switch
    {
        DeviceKind.Mouse => "",
        DeviceKind.Keyboard => "",
        DeviceKind.Headphones => "",
        DeviceKind.Gamepad => "",
        DeviceKind.Phone => "",
        _ => "", // Bluetooth
    };

    public const string Refresh = "";
    public const string Lightning = ""; // "lädt" text line; the battery icon draws its own bolt
    public const string Info = ""; // "Modell noch nicht bestätigt"
}
