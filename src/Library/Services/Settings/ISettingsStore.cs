namespace Wireless_Battery_Monitor_Widget.Services.Settings;

/// <summary>
/// Small persistent key/value store for user settings. Values are simple types
/// (string, bool, int, double, …); a missing key or a value of another type reads as absent.
/// </summary>
public interface ISettingsStore
{
    bool TryGet<T>(string key, out T value);

    void Set<T>(string key, T value) where T : notnull;

    void Remove(string key);
}
