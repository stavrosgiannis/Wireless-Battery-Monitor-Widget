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
    private UpdateService? _service;

    public UpdateServiceTests()
    {
        _settings = new AppSettings(_store, new FakeAutostart());
    }

    public void Dispose() => _service?.Dispose();

    private UpdateService Service(string current = "1.1.2")
    {
        var client = new HttpClient(_handler);
        UpdateChecker.ConfigureClient(client, current);
        _service = new UpdateService(new UpdateChecker(client), _settings, current, _time, action => action());
        _service.UpdateFound += (_, version) => _found.Add(version);
        return _service;
    }

    private void Latest(string tag) => _handler.Respond(HttpStatusCode.OK, $$"""{"tag_name":"{{tag}}"}""");

    /// <summary>Moves the clock and waits for a check the timer started.</summary>
    private async Task AdvanceAsync(TimeSpan by)
    {
        _time.Advance(by);
        for (int i = 0; i < 400 && _service!.IsChecking; i++) await Task.Delay(5);
        Assert.False(_service!.IsChecking);
    }

    [Fact]
    public async Task First_check_runs_a_minute_after_the_start()
    {
        var service = Service();
        Latest("v1.1.3");
        service.Start();

        await AdvanceAsync(UpdateService.StartupDelay - TimeSpan.FromSeconds(1));
        Assert.Empty(_handler.Requests);

        await AdvanceAsync(TimeSpan.FromSeconds(1));
        Assert.Single(_handler.Requests);
        Assert.Equal(V113, service.AvailableVersion);
        Assert.Equal(_time.GetUtcNow(), service.LastCheck);
    }

    [Fact]
    public async Task Then_once_a_day()
    {
        var service = Service();
        Latest("v1.1.2");
        Latest("v1.1.2");
        service.Start();

        await AdvanceAsync(UpdateService.StartupDelay);
        await AdvanceAsync(UpdateService.Interval - TimeSpan.FromMinutes(1));
        Assert.Single(_handler.Requests);

        await AdvanceAsync(TimeSpan.FromMinutes(1));
        Assert.Equal(2, _handler.Requests.Count);
        Assert.Null(service.AvailableVersion);
        Assert.Equal(UpdateCheckStatus.UpToDate, service.LastStatus);
    }

    [Fact]
    public async Task A_restart_within_the_day_does_not_ask_again()
    {
        _settings.UpdateLastCheck = _time.GetUtcNow() - TimeSpan.FromHours(20);
        var service = Service();
        Latest("v1.1.2");
        service.Start();

        await AdvanceAsync(TimeSpan.FromHours(4) - TimeSpan.FromSeconds(1));
        Assert.Empty(_handler.Requests);

        await AdvanceAsync(TimeSpan.FromSeconds(1));
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task A_failed_check_is_retried_after_an_hour()
    {
        var service = Service();
        _handler.Respond(HttpStatusCode.Forbidden);
        Latest("v1.1.3");
        service.Start();

        await AdvanceAsync(UpdateService.StartupDelay);
        Assert.Equal(UpdateCheckStatus.Failed, service.LastStatus);
        Assert.Null(service.LastCheck);
        Assert.Empty(_found);

        await AdvanceAsync(UpdateService.RetryDelay);
        Assert.Equal(2, _handler.Requests.Count);
        Assert.Equal([V113], _found);
    }

    [Fact]
    public async Task Each_new_version_is_announced_once()
    {
        var service = Service();
        Latest("v1.1.3");
        Latest("v1.1.3");
        Latest("v1.2.0");
        service.Start();

        await AdvanceAsync(UpdateService.StartupDelay);
        await AdvanceAsync(UpdateService.Interval);
        Assert.Equal([V113], _found);

        await AdvanceAsync(UpdateService.Interval);
        Assert.Equal([V113, new ReleaseVersion(1, 2, 0)], _found);
    }

    [Fact]
    public async Task A_version_announced_before_a_restart_is_not_announced_again()
    {
        _settings.UpdateNotifiedVersion = V113;
        var service = Service();
        Latest("v1.1.3");
        service.Start();

        await AdvanceAsync(UpdateService.StartupDelay);

        Assert.Empty(_found);
        Assert.Equal(V113, service.AvailableVersion); // the hint in the settings still shows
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
        Assert.Equal(V113, _settings.UpdateNotifiedVersion); // and none later for this version
    }

    [Fact]
    public async Task Check_now_works_with_the_automatic_check_off()
    {
        _settings.CheckForUpdates = false;
        var service = Service();
        Latest("v1.1.2");
        service.Start();

        var result = await service.CheckNowAsync();

        Assert.Equal(UpdateCheckStatus.UpToDate, result.Status);
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task Switched_off_it_never_asks()
    {
        _settings.CheckForUpdates = false;
        var service = Service();
        service.Start();

        await AdvanceAsync(TimeSpan.FromDays(3));

        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task Switching_off_stops_the_schedule_and_on_starts_it_again()
    {
        var service = Service();
        Latest("v1.1.2");
        service.Start();

        _settings.CheckForUpdates = false;
        await AdvanceAsync(TimeSpan.FromDays(1));
        Assert.Empty(_handler.Requests);

        _settings.CheckForUpdates = true;
        await AdvanceAsync(UpdateService.StartupDelay);
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task A_build_without_tag_never_asks()
    {
        var service = Service("0.0.0-dev");
        service.Start();

        await AdvanceAsync(TimeSpan.FromDays(2));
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
}
