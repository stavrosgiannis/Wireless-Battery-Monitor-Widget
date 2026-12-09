using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.Tests.Fakes;

/// <summary>An <see cref="ISettingsStore"/> in a dictionary; a value of another type reads as absent.</summary>
internal sealed class InMemorySettingsStore : ISettingsStore
{
    public Dictionary<string, object> Values { get; } = [];

    public bool TryGet<T>(string key, out T value)
    {
        if (Values.TryGetValue(key, out var raw) && raw is T typed)
        {
            value = typed;
            return true;
        }
        value = default!;
        return false;
    }

    public void Set<T>(string key, T value) where T : notnull => Values[key] = value;

    public void Remove(string key) => Values.Remove(key);
}
