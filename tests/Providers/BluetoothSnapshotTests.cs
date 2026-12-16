using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.Bluetooth;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

public class BluetoothSnapshotTests
{
    private static readonly Guid Headset = Guid.Parse("11111111-0000-0000-0000-000000000001");
    private static readonly Guid Mouse = Guid.Parse("11111111-0000-0000-0000-000000000002");

    private static BluetoothEndpoint Endpoint(string id, string name, Guid container = default,
        bool lowEnergy = false, bool connected = true) =>
        new() { Id = id, Name = name, ContainerId = container, IsLowEnergy = lowEnergy, IsConnected = connected };

    /// <summary>Answers from dictionaries and records the order of the battery reads.</summary>
    private sealed class Lookup : IBluetoothDeviceLookup
    {
        public Dictionary<Guid, int?> Pnp { get; } = [];
        public Dictionary<string, int?> Gatt { get; } = [];
        public Dictionary<string, DeviceKind> Kinds { get; } = [];
        public List<string> Calls { get; } = [];

        public Task<DeviceKind> GetKindAsync(BluetoothEndpoint primary)
        {
            Calls.Add($"kind:{primary.Id}");
            return Task.FromResult(Kinds.GetValueOrDefault(primary.Id, DeviceKind.Unknown));
        }

        public Task<int?> GetPnpBatteryAsync(Guid containerId)
        {
            Calls.Add($"pnp:{containerId}");
            return Task.FromResult(Pnp.GetValueOrDefault(containerId));
        }

        public Task<int?> GetGattBatteryAsync(string endpointId)
        {
            Calls.Add($"gatt:{endpointId}");
            return Task.FromResult(Gatt.GetValueOrDefault(endpointId));
        }
    }

    [Fact]
    public async Task Dual_mode_device_becomes_one_device_named_by_its_Classic_endpoint()
    {
        var lookup = new Lookup { Kinds = { ["classic"] = DeviceKind.Headphones }, Pnp = { [Headset] = 80 } };
        var snapshot = await BluetoothSnapshot.BuildAsync(
            [Endpoint("le", "Headset LE", Headset, lowEnergy: true), Endpoint("classic", "Headset", Headset)], lookup);

        var device = Assert.Single(snapshot.Devices);
        Assert.Equal(("classic", "Headset", DeviceKind.Headphones, ConnectionType.BluetoothClassic),
            (device.Id, device.Name, device.Kind, device.Connection));
        Assert.Equal(new BatteryState(80, IsCharging: null), device.Battery);
        Assert.Equal(["classic", "le"], snapshot.Connected.Select(e => e.Id));
        Assert.DoesNotContain("kind:le", lookup.Calls);
    }

    [Fact]
    public async Task LE_only_device_is_reported_as_LE()
    {
        var snapshot = await BluetoothSnapshot.BuildAsync([Endpoint("le", "Mouse", Mouse, lowEnergy: true)], new Lookup());
        Assert.Equal(ConnectionType.BluetoothLe, Assert.Single(snapshot.Devices).Connection);
    }

    [Fact]
    public async Task Endpoints_without_a_container_are_never_grouped()
    {
        var lookup = new Lookup();
        var snapshot = await BluetoothSnapshot.BuildAsync([Endpoint("a", "A"), Endpoint("b", "B")], lookup);
        Assert.Equal(["a", "b"], snapshot.Devices.Select(d => d.Id));
        Assert.DoesNotContain(lookup.Calls, c => c.StartsWith("pnp:", StringComparison.Ordinal)); // no container to ask
    }

    [Fact]
    public async Task Disconnected_endpoints_are_left_out()
    {
        var snapshot = await BluetoothSnapshot.BuildAsync(
            [Endpoint("on", "On", Mouse), Endpoint("off", "Off", Headset, connected: false)], new Lookup());
        Assert.Equal("on", Assert.Single(snapshot.Devices).Id);
        Assert.Equal("on", Assert.Single(snapshot.Connected).Id);
    }

    [Fact]
    public async Task PnP_level_wins_and_GATT_is_not_asked()
    {
        var lookup = new Lookup { Pnp = { [Mouse] = 40 }, Gatt = { ["le"] = 90 } };
        var snapshot = await BluetoothSnapshot.BuildAsync([Endpoint("le", "Mouse", Mouse, lowEnergy: true)], lookup);
        Assert.Equal(40, Assert.Single(snapshot.Devices).Battery?.Percent);
        Assert.DoesNotContain("gatt:le", lookup.Calls);
    }

    [Fact]
    public async Task Without_PnP_level_the_LE_endpoints_are_asked_over_GATT_in_turn()
    {
        var lookup = new Lookup { Gatt = { ["le2"] = 55, ["le3"] = 10 } };
        var snapshot = await BluetoothSnapshot.BuildAsync(
        [
            Endpoint("le1", "Earbuds", Headset, lowEnergy: true),
            Endpoint("le2", "Earbuds", Headset, lowEnergy: true),
            Endpoint("le3", "Earbuds", Headset, lowEnergy: true),
        ], lookup);

        Assert.Equal(55, Assert.Single(snapshot.Devices).Battery?.Percent);
        Assert.Equal(["kind:le1", $"pnp:{Headset}", "gatt:le1", "gatt:le2"], lookup.Calls); // le3 not asked
    }

    [Fact]
    public async Task Classic_only_device_without_PnP_level_has_no_battery()
    {
        var lookup = new Lookup();
        var snapshot = await BluetoothSnapshot.BuildAsync([Endpoint("classic", "Speaker", Headset)], lookup);
        Assert.Null(Assert.Single(snapshot.Devices).Battery);
        Assert.DoesNotContain(lookup.Calls, c => c.StartsWith("gatt:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(150, 100)]
    [InlineData(255, 100)]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(100, 100)]
    public async Task Levels_are_clamped(int raw, int expected)
    {
        var pnp = await BluetoothSnapshot.BuildAsync([Endpoint("a", "A", Mouse)], new Lookup { Pnp = { [Mouse] = raw } });
        Assert.Equal(expected, Assert.Single(pnp.Devices).Battery?.Percent);

        var gatt = await BluetoothSnapshot.BuildAsync([Endpoint("le", "B", Headset, lowEnergy: true)], new Lookup { Gatt = { ["le"] = raw } });
        Assert.Equal(expected, Assert.Single(gatt.Devices).Battery?.Percent);
    }

    [Fact]
    public async Task Devices_are_sorted_by_name_ignoring_case()
    {
        var snapshot = await BluetoothSnapshot.BuildAsync(
            [Endpoint("1", "zeta"), Endpoint("2", "Alpha"), Endpoint("3", "beta")], new Lookup());
        Assert.Equal(["Alpha", "beta", "zeta"], snapshot.Devices.Select(d => d.Name));
    }

    [Fact]
    public void From_reads_the_AEP_properties()
    {
        var le = BluetoothEndpoint.From("id", "Mouse", new Dictionary<string, object>
        {
            [BluetoothEndpoint.IsConnectedKey] = true,
            [BluetoothEndpoint.ContainerIdKey] = Mouse,
            [BluetoothEndpoint.ProtocolIdKey] = BluetoothEndpoint.BluetoothLeProtocolId,
        });
        Assert.Equal(("id", "Mouse", true, Mouse, true), (le.Id, le.Name, le.IsConnected, le.ContainerId, le.IsLowEnergy));

        var classic = BluetoothEndpoint.From("id2", "Headset", new Dictionary<string, object>
        {
            [BluetoothEndpoint.ProtocolIdKey] = Guid.Parse("e0cbf06c-cd8b-4647-bb8a-263b43f0f974"),
        });
        Assert.False(classic.IsLowEnergy);
        Assert.False(classic.IsConnected);
        Assert.Equal(Guid.Empty, classic.ContainerId);
    }

    [Fact]
    public void Apply_merges_only_the_properties_in_the_update()
    {
        var ep = Endpoint("id", "Old", Mouse);

        ep.Apply(new Dictionary<string, object> { [BluetoothEndpoint.IsConnectedKey] = false });
        Assert.Equal(("Old", false, Mouse), (ep.Name, ep.IsConnected, ep.ContainerId));

        ep.Apply(new Dictionary<string, object> { [BluetoothEndpoint.NameKey] = "New", [BluetoothEndpoint.ContainerIdKey] = Headset });
        Assert.Equal(("New", false, Headset), (ep.Name, ep.IsConnected, ep.ContainerId));
    }

    [Fact]
    public void Apply_ignores_empty_names_and_mistyped_values()
    {
        var ep = Endpoint("id", "Name", Mouse);
        ep.Apply(new Dictionary<string, object>
        {
            [BluetoothEndpoint.NameKey] = "",
            [BluetoothEndpoint.IsConnectedKey] = "false",
            [BluetoothEndpoint.ContainerIdKey] = Headset.ToString(),
        });
        Assert.Equal(("Name", true, Mouse), (ep.Name, ep.IsConnected, ep.ContainerId));
    }
}
