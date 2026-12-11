using System.Globalization;
using System.Text.Json;
using Wireless_Battery_Monitor_Widget.Composition;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

namespace Wireless_Battery_Monitor_Widget.Tests.Providers;

/// <summary>
/// Runs every recorded case in tests/Fixtures through the protocol its device table names (see
/// tests/Fixtures/README.md). A new model is tested by adding its fixture file.
/// </summary>
public class ProtocolFixtureTests
{
    private const string Path = @"\\?\HID#VID_FFFF&PID_FFFF#fixture";
    private const string BluetoothPath = @"\\?\HID#{00001124-0000-1000-8000-00805f9b34fb}_VID&0002ffff_PID&ffff#fixture";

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

        var templates = protocol.Queries(device);
        var replies = (c.Replies ?? [c.Reply ?? throw new InvalidOperationException("no reply")]).Select(hex =>
        {
            var reply = Convert.FromHexString(hex);
            if (fixture.ReportLength > reply.Length) Array.Resize(ref reply, fixture.ReportLength);
            return reply;
        }).ToList();
        Assert.True(replies.Count <= templates.Count, "more replies than queries");
        // Queries built from earlier answers (HidQuery.Resolve) are built from the recorded replies.
        var queries = templates.Select((t, i) => t.For(replies.Take(i).ToList())).Take(Math.Max(1, replies.Count)).ToList();
        var requests = c.Requests ?? (c.Request is { } one ? [one] : null);
        if (requests is not null)
            Assert.Equal(requests.Select(Convert.FromHexString), queries.Take(requests.Count).Select(q => q.Request));
        for (int i = 0; i < replies.Count; i++)
        {
            Assert.True(templates[i].IsReply(replies[i]), $"reply {i} not recognized by the listener's template of query {i}");
            Assert.True(queries[i].IsReply(replies[i]), $"reply {i} not recognized as the answer to query {i}");
            bool stops = queries[i].StopIf?.Invoke(replies[i]) == true;
            Assert.True(!stops || i == replies.Count - 1, $"reply {i} ends the reading, yet more replies follow");
        }
        Assert.True(replies.Count == templates.Count || queries[replies.Count - 1].StopIf?.Invoke(replies[^1]) == true,
            "a reply per query is needed unless the reading stops early");

        string path = c.Bluetooth ? BluetoothPath : Path;
        var result = protocol.ToDevice(device, path, replies);
        if (c.Offline)
        {
            Assert.Null(result);
            return;
        }

        Assert.NotNull(result);
        Assert.Equal(path, result.Id);
        Assert.Equal(c.DeviceName ?? device.Name, result.Name);
        Assert.Equal(device.Kind, result.Kind);
        if (c.Connection is not null) Assert.Equal(Enum.Parse<ConnectionType>(c.Connection), result.Connection);
        if (c.NoLevel) Assert.Null(result.Battery);
        else Assert.Equal(new BatteryState(c.Percent ?? -1, c.Charging), result.Battery);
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

    private sealed record FixtureCase(string Name, string? Request, List<string>? Requests, string? Reply, List<string>? Replies,
        bool Offline, int? Percent, bool? Charging, List<FixtureExtra>? Extra,
        bool Bluetooth = false, string? DeviceName = null, string? Connection = null, bool NoLevel = false);

    private sealed record FixtureExtra(string Kind, int Percent, bool? Charging);
}
