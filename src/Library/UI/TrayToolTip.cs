using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.UI;

/// <summary>
/// The tray icon's tooltip: one line per device with a battery level ("G502 X PLUS: 80 %", plus the
/// "charging" word while it charges), or the app name and "no devices" when none has one. The strings come in
/// through the <c>text</c> lookup of <see cref="Build"/> (<c>Strings.Get</c> in the app), so this stays free of WinUI and testable.
/// </summary>
internal static class TrayToolTip
{
    /// <param name="text">Looks up a UI string by its resource key.</param>
    public static string Build(IReadOnlyList<WirelessDevice> devices, Func<string, string> text)
    {
        var lines = devices
            .Where(d => d.Battery is not null)
            .Select(d => $"{d.Name}: {d.Battery!.Percent} %{(d.Battery.IsCharging == true ? " " + text("TrayToolTipCharging") : "")}")
            .ToList();
        return lines.Count == 0
            ? $"{text("AppDisplayName")}\n{text("TrayToolTipNone")}"
            : string.Join("\n", lines);
    }
}
