using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Services;

/// <summary>
/// The UI language. Applied once at start, before the first window loads its strings; XAML texts
/// (x:Uid) are resolved when a window is created, so a change takes effect after a restart.
/// </summary>
public static class LanguageService
{
    /// <summary>The language the running app was started with.</summary>
    public static AppLanguage Active { get; private set; } = AppLanguage.Automatic;

    public static void Apply(AppLanguage language)
    {
        Active = language;
        string tag = language switch
        {
            AppLanguage.German => "de-DE",
            AppLanguage.English => "en-US",
            _ => FromWindows(),
        };
        try
        {
            Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = tag;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Language", $"Override '{tag}' failed: {ex.Message}");
        }
    }

    /// <summary>
    /// "Automatisch": the first of the user's Windows languages the app has (German or English), else
    /// "" (the default, German). Always an explicit tag: clearing a stored override with "" did not bring
    /// the Windows language back after "English" had been chosen once.
    /// </summary>
    private static string FromWindows()
    {
        foreach (string language in Windows.System.UserProfile.GlobalizationPreferences.Languages)
        {
            if (language.StartsWith("de", StringComparison.OrdinalIgnoreCase)) return "de-DE";
            if (language.StartsWith("en", StringComparison.OrdinalIgnoreCase)) return "en-US";
        }
        return "";
    }
}
