using Microsoft.UI.Xaml;
using Microsoft.Win32;

namespace Wireless_Battery_Monitor_Widget.Interop;

/// <summary>The Windows mode (taskbar, tray flyouts), which can differ from the app mode.</summary>
internal static class SystemTheme
{
    public static ElementTheme Current()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        bool light = key?.GetValue("SystemUsesLightTheme") is int v && v == 1;
        return light ? ElementTheme.Light : ElementTheme.Dark;
    }

    /// <summary>Sets <paramref name="root"/> to the Windows mode if it differs.</summary>
    public static void Apply(FrameworkElement root)
    {
        var theme = Current();
        if (root.RequestedTheme != theme) root.RequestedTheme = theme;
    }
}
