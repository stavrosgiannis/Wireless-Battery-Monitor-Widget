using System.Net;
using System.Runtime.InteropServices;
using Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;
using Wireless_Battery_Monitor_Widget.Services.Devices;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;
using Wireless_Battery_Monitor_Widget.Tests.Services;

namespace Wireless_Battery_Monitor_Widget.Tests.Devices;

public sealed class DeviceUpdaterTests : IDisposable
{
    private const string Newer = "2026.12.20.800";
    private static readonly byte[] Program = [1, 2, 3];

    private readonly TempFolder _temp = new();
    private readonly FakeHttpHandler _api = new();
    private readonly FakeHttpHandler _download = new();
    private readonly FakeDeviceReaders _readers;
    private readonly DeviceReaderHost _host;
    private readonly DeviceUpdater _updater;

    public DeviceUpdaterTests()
    {
        _readers = new(_temp.Path);
        _readers.AddBundled("2026.12.1.0");
        _host = new(_readers.Programs, _readers.Start, TimeProvider.System);
        _updater = new(new HttpClient(_api), new HttpClient(_download), _host, _readers.Programs, Architecture.X64);
    }

    public void Dispose()
    {
        _host.Dispose();
        _temp.Dispose();
    }

    private static string Asset(string version, int protocol = DevicePrograms.Protocol, string arch = "x64") =>
        $"WirelessBatteryMonitor.Devices-p{protocol}-{version}-win-{arch}.exe";

    private static string Release(string version, params string[] assets) =>
        FakePackage.ReleaseJson($"devices-{version}", [.. assets.Select(a => (a, Program, true))]);

    private void Releases(params string[] releases) => _api.Respond(HttpStatusCode.OK, $"[{string.Join(',', releases)}]");

    private string Downloaded => _readers.Programs.DownloadPath(Version.Parse(Newer));

    [Fact]
    public async Task Fetches_the_newest_device_state_and_uses_it_at_once()
    {
        Releases(
            FakePackage.ReleaseJson("v9.0.0", ("WirelessBatteryMonitor-9.0.0-win-x64.zip", Program, true)),
            Release("2026.12.10.0", Asset("2026.12.10.0")),
            Release(Newer, Asset(Newer, arch: "arm64"), Asset(Newer)));
        _download.Respond(HttpStatusCode.OK, Program);

        Assert.Equal(DeviceUpdateStatus.Updated, await _updater.UpdateAsync());

        Assert.EndsWith($"/devices-{Newer}/{Asset(Newer)}", Assert.Single(_download.Requests).RequestUri!.ToString(), StringComparison.Ordinal);
        Assert.Equal(Program, await File.ReadAllBytesAsync(Downloaded, TestContext.Current.CancellationToken));
        Assert.Equal(Newer, _host.Current!.Value.Info.Version.ToString());
        Assert.Equal([Path.GetFileName(Downloaded)], Directory.GetFiles(_readers.Programs.DownloadDir).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Nothing_newer_is_up_to_date()
    {
        Releases(Release("2026.12.1.0", Asset("2026.12.1.0")), Release("2026.11.1.0", Asset("2026.11.1.0")));

        Assert.Equal(DeviceUpdateStatus.UpToDate, await _updater.UpdateAsync());
        Assert.Equal(DeviceUpdateStatus.UpToDate, _updater.LastStatus);
        Assert.Empty(_download.Requests);
    }

    [Fact]
    public async Task A_state_for_a_newer_protocol_needs_a_newer_app()
    {
        Releases(Release(Newer, Asset(Newer, protocol: DevicePrograms.Protocol + 1)));

        Assert.Equal(DeviceUpdateStatus.NeedsNewerApp, await _updater.UpdateAsync());
    }

    [Fact]
    public async Task A_wrong_checksum_changes_nothing()
    {
        Releases(Release(Newer, Asset(Newer)));
        _download.Respond(HttpStatusCode.OK, [1, 2, 4]);

        Assert.Equal(DeviceUpdateStatus.Failed, await _updater.UpdateAsync());

        Assert.Empty(Directory.GetFiles(_readers.Programs.DownloadDir));
        Assert.Equal("2026.12.1.0", _host.Current!.Value.Info.Version.ToString());
    }

    [Fact]
    public async Task A_program_that_does_not_run_is_deleted_and_the_old_one_goes_on()
    {
        Releases(Release(Newer, Asset(Newer)));
        _download.Respond(HttpStatusCode.OK, Program);
        _readers.Broken.Add(FakeDeviceReaders.FileName(Newer));

        Assert.Equal(DeviceUpdateStatus.Failed, await _updater.UpdateAsync());

        Assert.False(File.Exists(Downloaded));
        Assert.Equal("2026.12.1.0", _host.Current!.Value.Info.Version.ToString());
        Assert.Equal(1, _readers.Running);
    }

    [Fact]
    public async Task A_program_that_cannot_read_the_devices_gives_way_to_the_fetched_one_before_it()
    {
        string before = _readers.AddDownload("2026.12.10.0");
        Releases(Release(Newer, Asset(Newer)));
        _download.Respond(HttpStatusCode.OK, Program);
        _readers.FailingReads.Add(FakeDeviceReaders.FileName(Newer));

        Assert.Equal(DeviceUpdateStatus.Failed, await _updater.UpdateAsync());

        Assert.False(File.Exists(Downloaded));
        Assert.True(File.Exists(before));
        Assert.Equal("2026.12.10.0", _host.Current!.Value.Info.Version.ToString());
    }

    [Fact]
    public async Task Offline_is_a_failure_not_an_exception()
    {
        _api.Throw(new HttpRequestException("offline"));

        Assert.Equal(DeviceUpdateStatus.Failed, await _updater.UpdateAsync());
        Assert.False(_updater.IsRunning);
    }

    [Fact]
    public async Task Tells_when_it_starts_and_ends()
    {
        List<(bool, DeviceUpdateStatus?)> states = [];
        _updater.StateChanged += (_, _) => states.Add((_updater.IsRunning, _updater.LastStatus));
        Releases();

        await _updater.UpdateAsync();

        Assert.Equal((false, DeviceUpdateStatus.UpToDate), states[^1]);
        Assert.Equal(2, states.Count);
    }
}
