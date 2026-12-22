using System.Text.Json.Serialization;

namespace Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;

/// <summary>A device the helper program reports (Device in native/device-reader/src/reply.rs).</summary>
/// <param name="Key">The same for the same device on every read.</param>
/// <param name="Kind">"mouse", "keyboard", "headphones", "gamepad", "phone", "other".</param>
/// <param name="Connection">"bluetooth", "receiver", "station", "cable".</param>
/// <param name="Percent">Null: connected, but the level is not known.</param>
/// <param name="Dock">The spare battery in the device's charging dock.</param>
/// <param name="Case">The charging case of earbuds.</param>
internal sealed record ReaderDevice(
    string Key, string Name, string Kind, string Connection, int? Percent, bool Charging,
    ReaderBattery? Dock = null, ReaderBattery? Case = null);

internal sealed record ReaderBattery(int Percent, bool? Charging);

/// <summary>What the helper program says about itself.</summary>
/// <param name="Commit">The BatteryHub commit it was built from.</param>
/// <param name="Families">Every device family it supports, for the search.</param>
public sealed record DeviceReaderInfo(int Protocol, Version Version, string Commit, IReadOnlyList<DeviceFamily> Families)
{
    /// <summary>When the devices were last changed: the version is the time of the BatteryHub commit, see <see cref="DeviceProgram"/>.</summary>
    [JsonIgnore]
    public DateTimeOffset ChangedAt =>
        new(Version.Major, Version.Minor, Version.Build, Version.Revision / 100, Version.Revision % 100, 0, TimeSpan.Zero);
}

/// <summary>A row of BatteryHub's list of supported devices.</summary>
/// <param name="Notes">Models, USB ids and remarks, in English.</param>
public sealed record DeviceFamily(string Name, string Notes);

/// <summary>Any reply line: devices, or an error.</summary>
internal sealed record ReaderReply(IReadOnlyList<ReaderDevice>? Devices, string? Error);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ReaderReply))]
[JsonSerializable(typeof(DeviceReaderInfo))]
internal sealed partial class ReaderJson : JsonSerializerContext;
