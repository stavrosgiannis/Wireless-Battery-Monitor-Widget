namespace Wireless_Battery_Monitor_Widget.Services.Diagnostics;

/// <summary>
/// What a developer needs to add a device: app and Windows version, the devices the app already
/// recognizes, the USB HID collections of interest and the connected Bluetooth devices. In English
/// (it goes to the issue tracker). Never contains serial numbers, device paths, Bluetooth addresses,
/// the user or machine name.
/// </summary>
public sealed record DeviceReport(string AppVersion, string WindowsVersion, string Diagnostics)
{
    /// <summary>The whole report as plain text, e.g. for the clipboard.</summary>
    public string ToText() => $"App: {AppVersion}\nWindows: {WindowsVersion}\n\n{Diagnostics}";
}
