using System.Net;
using Microsoft.Extensions.Time.Testing;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.Services.Updates;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

public sealed class UpdateServiceTests : IDisposable
{
    private static readonly ReleaseVersion V112 = new(1, 1, 2);
    private static readonly ReleaseVersion V113 = new(1, 1, 3);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero));
    private readonly FakeHttpHandler _handler = new();
    private readonly InMemorySettingsStore _store = new();
    private readonly AppSettings _settings;
    private readonly List<ReleaseVersion> _found = [];

    public UpdateServiceTests()
    {
        _settings = new AppSettings(_store, new FakeAutostart());
    }

    public void Dispose() => _handler.Dispose();

    private UpdateService Service(string current = "1.1.2")
    {
        var client = new HttpClient(_handler);
        UpdateChecker.ConfigureClient(client, current);
        var service = new UpdateService(new UpdateChecker(client), _settings, current, _time);
        service.UpdateFound += (_, version) => _found.Add(version);
        return service;
    }

    private void Latest(string tag) => _handler.Respond(HttpStatusCode.OK, $$"""{"tag_name":"{{tag}}"}""");

    [Fact]
    public async Task Checks_once_at_the_start()
    {
        var service = Service();
        Latest("v1.1.3");

        await service.StartAsync();

        Assert.Single(_handler.Requests);
        Assert.Equal(V113, service.AvailableVersion);
        Assert.Equal(_time.GetUtcNow(), service.LastCheck);
        Assert.Equal([V113], _found);
    }

    [Fact]
    public async Task Up_to_date_shows_no_notification()
    {
        var service = Service();
        Latest("v1.1.2");

        await service.StartAsync();

        Assert.Null(service.AvailableVersion);
        Assert.Equal(UpdateCheckStatus.UpToDate, service.LastStatus);
        Assert.Empty(_found);
    }

    [Fact]
    public async Task Every_start_asks_again()
    {
        _settings.UpdateLastCheck = _time.GetUtcNow() - TimeSpan.FromMinutes(5);
        var service = Service();
        Latest("v1.1.2");

        await service.StartAsync();

        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task A_failed_check_stays_quiet_and_keeps_what_was_found_before()
    {
        _settings.UpdateLatestVersion = V113;
        _settings.UpdateNotifiedVersion = V113;
        var service = Service();
        _handler.Respond(HttpStatusCode.Forbidden);

        await service.StartAsync();

        Assert.Equal(UpdateCheckStatus.Failed, service.LastStatus);
        Assert.Null(service.LastCheck);
        Assert.Equal(V113, service.AvailableVersion);
        Assert.Empty(_found);
        Assert.Single(_handler.Requests); // no retry
    }

    [Fact]
    public async Task A_version_announced_at_an_earlier_start_is_not_announced_again()
    {
        _settings.UpdateNotifiedVersion = V113;
        var service = Service();
        Latest("v1.1.3");

        await service.StartAsync();

        Assert.Empty(_found);
        Assert.Equal(V113, service.AvailableVersion); // the hint in the settings still shows
    }

    [Fact]
    public async Task A_newer_version_than_the_announced_one_is_announced()
    {
        _settings.UpdateNotifiedVersion = V113;
        var service = Service();
        Latest("v1.2.0");

        await service.StartAsync();

        Assert.Equal([new ReleaseVersion(1, 2, 0)], _found);
        Assert.Equal(new ReleaseVersion(1, 2, 0), _settings.UpdateNotifiedVersion);
    }

    [Fact]
    public async Task Switched_off_it_does_not_ask_at_the_start()
    {
        _settings.CheckForUpdates = false;
        var service = Service();

        await service.StartAsync();

        Assert.Empty(_handler.Requests);
        Assert.Null(service.LastStatus);
    }

    [Fact]
    public async Task Check_now_shows_the_result_without_a_notification()
    {
        var service = Service();
        Latest("v1.1.3");

        var result = await service.CheckNowAsync();

        Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
        Assert.Equal(V113, service.AvailableVersion);
        Assert.Empty(_found);
        Assert.Equal(V113, _settings.UpdateNotifiedVersion); // and none at the next start for this version
    }

    [Fact]
    public async Task Check_now_works_with_the_automatic_check_off()
    {
        _settings.CheckForUpdates = false;
        var service = Service();
        Latest("v1.1.2");

        var result = await service.CheckNowAsync();

        Assert.Equal(UpdateCheckStatus.UpToDate, result.Status);
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task A_build_without_tag_never_asks()
    {
        var service = Service("0.0.0-dev");

        await service.StartAsync();
        var result = await service.CheckNowAsync();

        Assert.False(service.CanCheck);
        Assert.Equal(UpdateCheckStatus.Skipped, result.Status);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task A_dev_build_after_the_latest_tag_is_up_to_date()
    {
        var service = Service("1.1.2-dev.5");
        Latest("v1.1.2");

        var result = await service.CheckNowAsync();

        Assert.Equal(UpdateCheckStatus.UpToDate, result.Status);
        Assert.Null(service.AvailableVersion);
    }

    [Fact]
    public void After_installing_the_update_the_hint_is_gone()
    {
        _settings.UpdateLatestVersion = V113; // found while 1.1.2 ran
        var service = Service("1.1.3");

        Assert.Null(service.AvailableVersion);
    }

    [Fact]
    public async Task Raises_state_changes_around_a_check()
    {
        var service = Service();
        Latest("v1.1.3");
        var states = new List<bool>();
        service.StateChanged += (_, _) => states.Add(service.IsChecking);

        await service.CheckNowAsync();

        Assert.Equal([true, false], states);
    }

    [Fact]
    public void Reset_to_defaults_turns_the_check_back_on_and_keeps_what_was_found()
    {
        _settings.CheckForUpdates = false;
        _settings.UpdateNotifiedVersion = V113;

        _settings.ResetToDefaults();

        Assert.True(_settings.CheckForUpdates);
        Assert.Equal(V113, _settings.UpdateNotifiedVersion);
    }

    [Fact]
    public void The_check_is_on_by_default() => Assert.True(_settings.CheckForUpdates);

    [Fact]
    public void Stored_state_round_trips()
    {
        var time = new DateTimeOffset(2026, 12, 10, 9, 30, 0, TimeSpan.FromHours(1));
        _settings.UpdateLastCheck = time;
        _settings.UpdateLatestVersion = V112;

        Assert.Equal(time, _settings.UpdateLastCheck);
        Assert.Equal(V112, _settings.UpdateLatestVersion);
        Assert.Equal("1.1.2", _store.Values["Updates.LatestVersion"]);

        _store.Values["Updates.LastCheckUtc"] = "garbage";
        _store.Values["Updates.LatestVersion"] = "nightly";
        Assert.Null(_settings.UpdateLastCheck);
        Assert.Null(_settings.UpdateLatestVersion);
    }

    private (UpdateService Service, FakeHttpHandler Download, TempFolder Temp) ServiceWithInstaller()
    {
        var temp = new TempFolder();
        string appDir = temp.Combine("app");
        TempFolder.WriteFiles(appDir, new Dictionary<string, string> { [FakePackage.ExeName] = "old" });
        var api = new HttpClient(_handler);
        UpdateChecker.ConfigureClient(api, "1.1.2");
        var downloadHandler = new FakeHttpHandler();
        var checker = new UpdateChecker(api);
        var installer = new UpdateInstaller(checker, new HttpClient(downloadHandler), UpdatePackageKind.Portable, appDir,
            FakePackage.ExeName, System.Runtime.InteropServices.Architecture.X64);
        var service = new UpdateService(checker, _settings, "1.1.2", _time, installer);
        return (service, downloadHandler, temp);
    }

    [Fact]
    public async Task Install_is_offered_only_with_a_newer_version_and_an_installer()
    {
        Assert.False(Service().CanInstall); // no installer

        var (service, _, temp) = ServiceWithInstaller();
        using var _ = temp;
        Assert.False(service.CanInstall); // nothing found yet

        Latest("v1.1.3");
        await service.StartAsync();
        Assert.True(service.CanInstall);
    }

    [Fact]
    public async Task Install_downloads_and_reports_the_ready_update()
    {
        var (service, download, temp) = ServiceWithInstaller();
        using var _ = temp;
        Latest("v1.1.3");
        await service.StartAsync();

        byte[] zip = FakePackage.Zip(new Dictionary<string, string> { [FakePackage.ExeName] = "new" });
        _handler.Respond(HttpStatusCode.OK, FakePackage.ReleaseJson("v1.1.3", ("WirelessBatteryMonitor-1.1.3-win-x64.zip", zip, true)));
        download.Respond(HttpStatusCode.OK, zip);
        PreparedUpdate? ready = null;
        service.UpdateReady += (_, prepared) => ready = prepared;

        var result = await service.InstallAsync();

        Assert.NotNull(result.Prepared);
        Assert.Equal(result.Prepared, ready);
        Assert.Equal(V113, ready!.Version);
        Assert.False(service.IsInstalling);
        Assert.Null(service.LastInstallError);
    }

    [Fact]
    public async Task A_failed_install_is_reported_and_changes_nothing()
    {
        var (service, _, temp) = ServiceWithInstaller();
        using var _ = temp;
        Latest("v1.1.3");
        await service.StartAsync();

        _handler.Respond(HttpStatusCode.InternalServerError);
        UpdateInstallError? failed = null;
        service.InstallFailed += (_, error) => failed = error;

        var result = await service.InstallAsync();

        Assert.Equal(UpdateInstallError.DownloadFailed, result.Error);
        Assert.Equal(UpdateInstallError.DownloadFailed, failed);
        Assert.Equal(UpdateInstallError.DownloadFailed, service.LastInstallError);
        Assert.Equal(V113, service.AvailableVersion);
    }
}
