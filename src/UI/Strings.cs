using System.Globalization;
using Microsoft.Windows.ApplicationModel.Resources;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.UI;

/// <summary>
/// UI strings from Strings/&lt;language&gt;/Resources.resw (German is the default language, English the
/// other). XAML uses x:Uid; code uses <see cref="Get"/> / <see cref="Format"/>. A missing string shows
/// its key instead of failing.
/// </summary>
internal static class Strings
{
    private static readonly Lazy<ResourceLoader?> Loader = new(() =>
    {
        try
        {
            return new ResourceLoader();
        }
        catch (Exception ex)
        {
            AppLog.Warn("Strings", $"Resources unavailable: {ex.Message}");
            return null;
        }
    });

    public static string Get(string key)
    {
        try
        {
            string? value = Loader.Value?.GetString(key);
            return string.IsNullOrEmpty(value) ? key : value;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Strings", $"'{key}': {ex.Message}");
            return key;
        }
    }

    public static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);
}
