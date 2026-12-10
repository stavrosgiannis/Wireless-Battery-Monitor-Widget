using Microsoft.UI.Xaml;
using Microsoft.Win32;
using Wireless_Battery_Monitor_Widget.Services.Settings;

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

    /// <summary>The theme for the user's choice: light, dark, or the Windows mode.</summary>
    public static ElementTheme Resolve(AppTheme choice) => choice switch
    {
        AppTheme.Light => ElementTheme.Light,
        AppTheme.Dark => ElementTheme.Dark,
        _ => Current(),
    };

    /// <summary>Sets <paramref name="root"/> to the chosen theme (default: the Windows mode) if it differs.</summary>
    public static void Apply(FrameworkElement root, AppTheme choice = AppTheme.System)
    {
        var theme = Resolve(choice);
        if (root.RequestedTheme != theme) root.RequestedTheme = theme;
    }
}
