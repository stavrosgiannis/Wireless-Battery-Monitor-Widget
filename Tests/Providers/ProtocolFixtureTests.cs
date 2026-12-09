using System.Globalization;
using System.Text.Json;
using Wireless_Battery_Monitor_Widget.Composition;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

/// <summary>
/// Runs every recorded case in Tests/Fixtures through the protocol its device table names (see
/// Tests/Fixtures/README.md). A new model is tested by adding its fixture file.
/// </summary>
public class ProtocolFixtureTests
{
    private const string Path = @"\\?\HID#VID_FFFF&PID_FFFF#fixture";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();
        foreach (var (file, fixture) in Fixtures())
            foreach (var c in fixture.Cases) data.Add(file, c.Name);
        return data;
    }

    [Fact]
    public void Every_fixture_names_a_device_table_entry()
    {
        Assert.NotEmpty(Fixtures());
        foreach (var (file, fixture) in Fixtures())
        {
            Assert.True(Find(fixture) is not null, $"{file}: no table entry for {fixture.VendorId}:{fixture.ProductId}");
            Assert.NotEmpty(fixture.Cases);
            Assert.False(string.IsNullOrWhiteSpace(fixture.Source), $"{file}: source missing");
        }
    }

    [Fact]
    public void Every_table_entry_that_someone_confirmed_has_a_fixture()
    {
        var covered = Fixtures().Select(f => Find(f.Fixture)?.Device).ToHashSet();
        var missing = DeviceCatalog.HidTables.SelectMany(t => t.Devices)
            .Where(d => d.Support != SupportLevel.Untested && !covered.Contains(d))
            .Select(d => $"{d.Name} ({d.VendorId:X4}:{d.ProductId:X4})");
        Assert.Empty(missing);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Case_decodes_as_recorded(string file, string caseName)
    {
        var fixture = Fixtures().Single(f => f.File == file).Fixture;
        var c = fixture.Cases.Single(x => x.Name == caseName);
        var (device, protocol) = Find(fixture) ?? throw new InvalidOperationException("no table entry");

        if (c.Request is { } request)
            Assert.Equal(Convert.FromHexString(request), protocol.StatusRequest(device));

        var reply = Convert.FromHexString(c.Reply);
        if (fixture.ReportLength > reply.Length) Array.Resize(ref reply, fixture.ReportLength);
        Assert.True(protocol.IsStatusReply(device, reply), "not recognized as the status reply");

        var result = protocol.ToDevice(device, Path, reply);
        if (c.Offline)
        {
            Assert.Null(result);
            return;
        }

        Assert.NotNull(result);
        Assert.Equal(Path, result.Id);
        Assert.Equal(device.Name, result.Name);
        Assert.Equal(device.Kind, result.Kind);
        Assert.Equal(new BatteryState(c.Percent ?? -1, c.Charging), result.Battery);
        var extras = (c.Extra ?? []).Select(e => new ExtraBattery(Enum.Parse<ExtraBatteryKind>(e.Kind), new BatteryState(e.Percent, e.Charging)));
        Assert.Equal(extras, result.ExtraBatteries);
    }

    private static (DeviceDescriptor Device, IHidBatteryProtocol Protocol)? Find(Fixture f)
    {
        foreach (var (_, devices, protocols) in DeviceCatalog.HidTables)
        {
            var device = devices.FirstOrDefault(d => d.VendorId == Hex(f.VendorId) && d.ProductId == Hex(f.ProductId)
                && d.UsagePage == Hex(f.UsagePage) && d.Usage == Hex(f.Usage));
            if (device is not null) return (device, protocols.Single(p => p.Id == device.Protocol));
        }
        return null;
    }

    private static ushort Hex(string value) => ushort.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    private static List<(string File, Fixture Fixture)> Fixtures()
    {
        string root = System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures");
        return [.. Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(f => (System.IO.Path.GetRelativePath(root, f).Replace('\\', '/'),
                JsonSerializer.Deserialize<Fixture>(File.ReadAllText(f), Json)!))];
    }

    private sealed record Fixture(string Model, string VendorId, string ProductId, string UsagePage, string Usage,
        int ReportLength, string Source, List<FixtureCase> Cases);

    private sealed record FixtureCase(string Name, string? Request, string Reply, bool Offline, int? Percent,
        bool? Charging, List<FixtureExtra>? Extra);

    private sealed record FixtureExtra(string Kind, int Percent, bool? Charging);
}
