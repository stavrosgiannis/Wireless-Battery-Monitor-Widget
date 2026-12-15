using System.Globalization;
using System.Text.Json;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Services.Settings;

/// <summary>
/// <see cref="ISettingsStore"/> in a JSON file, for the unpackaged (portable) app, which has no
/// ApplicationData: %LOCALAPPDATA%\WirelessBatteryMonitor\settings.json by default. Every change is
/// written at once, atomically (temp file, then replace), so a crash never leaves half a file.
/// A file that cannot be read is kept as settings.json.bad and the defaults are used.
/// Values are strings, bools and numbers; numbers are read back as the type asked for (int or double).
/// </summary>
public sealed class JsonFileSettingsStore : ISettingsStore
{
    private readonly string _path;
    private readonly Dictionary<string, object> _values;
    private readonly Lock _lock = new();

    public JsonFileSettingsStore() : this(DefaultPath) { }

    public JsonFileSettingsStore(string path)
    {
        _path = path;
        _values = Load(path);
    }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WirelessBatteryMonitor",
        "settings.json");

    public bool TryGet<T>(string key, out T value)
    {
        lock (_lock)
        {
            if (_values.TryGetValue(key, out var raw) && TryConvert(raw, out value)) return true;
        }
        value = default!;
        return false;
    }

    public void Set<T>(string key, T value) where T : notnull
    {
        lock (_lock)
        {
            _values[key] = value;
            Save();
        }
    }

    public void Remove(string key)
    {
        lock (_lock)
        {
            if (_values.Remove(key)) Save();
        }
    }

    private static bool TryConvert<T>(object raw, out T value)
    {
        value = default!;
        if (raw is T typed)
        {
            value = typed;
            return true;
        }
        if (raw is not JsonElement element) return false;

        object? converted = element.ValueKind switch
        {
            JsonValueKind.String when typeof(T) == typeof(string) => element.GetString(),
            JsonValueKind.True or JsonValueKind.False when typeof(T) == typeof(bool) => element.GetBoolean(),
            JsonValueKind.Number when typeof(T) == typeof(int) && element.TryGetInt32(out int i) => i,
            JsonValueKind.Number when typeof(T) == typeof(long) && element.TryGetInt64(out long l) => l,
            JsonValueKind.Number when typeof(T) == typeof(double) && element.TryGetDouble(out double d) => d,
            _ => null,
        };
        if (converted is T result)
        {
            value = result;
            return true;
        }
        return false;
    }

    private static Dictionary<string, object> Load(string path)
    {
        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        if (!File.Exists(path)) return values;
        try
        {
            // As text: a UTF-8 BOM (e.g. after editing the file by hand) is skipped.
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var property in document.RootElement.EnumerateObject())
                values[property.Name] = property.Value.Clone();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            AppLog.Warn("Settings", $"{path} is not valid, starting with defaults: {ex.Message}");
            TryKeepBadFile(path);
            values.Clear();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("Settings", $"Reading {path} failed, starting with defaults: {ex.Message}");
        }
        return values;
    }

    private static void TryKeepBadFile(string path)
    {
        try
        {
            File.Move(path, path + ".bad", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("Settings", $"Keeping the bad file failed: {ex.Message}");
        }
    }

    private void Save()
    {
        string temp = _path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                foreach (var (key, value) in _values.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(key);
                    WriteValue(writer, value);
                }
                writer.WriteEndObject();
            }
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("Settings", $"Writing {_path} failed: {ex.Message}");
        }
    }

    private static void WriteValue(Utf8JsonWriter writer, object value)
    {
        switch (value)
        {
            case JsonElement element: element.WriteTo(writer); break;
            case string s: writer.WriteStringValue(s); break;
            case bool b: writer.WriteBooleanValue(b); break;
            case int i: writer.WriteNumberValue(i); break;
            case long l: writer.WriteNumberValue(l); break;
            case double d when double.IsFinite(d): writer.WriteNumberValue(d); break;
            case float f when float.IsFinite(f): writer.WriteNumberValue(f); break;
            default: writer.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture)); break;
        }
    }
}
