namespace Wireless_Battery_Monitor_Widget.Providers.Bluetooth;

/// <summary>
/// One paired Bluetooth association endpoint (AEP) as the endpoint watcher reports it. A dual-mode device has
/// two of them, a Classic and an LE one, with the same <see cref="ContainerId"/>. Mutable: the watcher's
/// Updated events are merged in with <see cref="Apply"/>. Free of WinRT types, so it is unit-tested.
/// </summary>
internal sealed class BluetoothEndpoint
{
    public const string IsConnectedKey = "System.Devices.Aep.IsConnected";
    public const string ContainerIdKey = "System.Devices.Aep.ContainerId";
    public const string ProtocolIdKey = "System.Devices.Aep.ProtocolId";
    public const string NameKey = "System.ItemNameDisplay";
    public static readonly Guid BluetoothLeProtocolId = new("bb7bb05e-5972-42b5-94fc-76eaa7084d49");

    public required string Id { get; init; }
    public required string Name { get; set; }
    public bool IsConnected { get; set; }
    public Guid ContainerId { get; set; }
    public bool IsLowEnergy { get; init; }

    /// <summary>An endpoint from the watcher's Added event (id, name and the requested properties).</summary>
    public static BluetoothEndpoint From(string id, string name, IReadOnlyDictionary<string, object> properties)
    {
        var ep = new BluetoothEndpoint
        {
            Id = id,
            Name = name,
            IsLowEnergy = properties.TryGetValue(ProtocolIdKey, out var p) && p is Guid g && g == BluetoothLeProtocolId,
        };
        ep.Apply(properties);
        return ep;
    }

    /// <summary>
    /// Merges the properties of an Updated event. An update carries only what changed, so a missing (or
    /// mistyped) property keeps its value, and an empty name never replaces a known one.
    /// </summary>
    public void Apply(IReadOnlyDictionary<string, object> properties)
    {
        if (properties.TryGetValue(IsConnectedKey, out var c) && c is bool connected) IsConnected = connected;
        if (properties.TryGetValue(ContainerIdKey, out var id) && id is Guid container) ContainerId = container;
        if (properties.TryGetValue(NameKey, out var n) && n is string name && name.Length > 0) Name = name;
    }
}
