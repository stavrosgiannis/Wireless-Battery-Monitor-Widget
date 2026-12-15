using Windows.Storage;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Services.Settings;

/// <summary>
/// <see cref="ISettingsStore"/> on the package's ApplicationData.LocalSettings, which survives app
/// restarts and updates and is removed with the app. Only used with package identity; the unpackaged
/// (portable) app uses <see cref="JsonFileSettingsStore"/>. Should LocalSettings still be unavailable,
/// the values are only kept in memory for this run.
/// </summary>
public sealed class LocalSettingsStore : ISettingsStore
{
    private readonly IDictionary<string, object> _values;

    public LocalSettingsStore()
    {
        try
        {
            _values = ApplicationData.Current.LocalSettings.Values;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Settings", $"LocalSettings unavailable, keeping settings in memory: {ex.Message}");
            _values = new Dictionary<string, object>();
        }
    }

    public bool TryGet<T>(string key, out T value)
    {
        try
        {
            if (_values.TryGetValue(key, out var raw) && raw is T typed)
            {
                value = typed;
                return true;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("Settings", $"Reading '{key}' failed: {ex.Message}");
        }
        value = default!;
        return false;
    }

    public void Set<T>(string key, T value) where T : notnull
    {
        try
        {
            _values[key] = value;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Settings", $"Writing '{key}' failed: {ex.Message}");
        }
    }

    public void Remove(string key)
    {
        try
        {
            _values.Remove(key);
        }
        catch (Exception ex)
        {
            AppLog.Warn("Settings", $"Removing '{key}' failed: {ex.Message}");
        }
    }
}
