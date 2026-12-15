using System.Net;
using Wireless_Battery_Monitor_Widget.Services.Updates;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

public sealed class UpdateCheckerTests : IDisposable
{
    private static readonly ReleaseVersion V111 = new(1, 1, 1);
    private static readonly ReleaseVersion V112 = new(1, 1, 2);

    private readonly FakeHttpHandler _handler = new();
    private readonly UpdateChecker _checker;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public UpdateCheckerTests()
    {
        var client = new HttpClient(_handler);
        UpdateChecker.ConfigureClient(client, "1.1.1-dev.3");
        _checker = new UpdateChecker(client);
    }

    public void Dispose() => _handler.Dispose();

    /// <summary>A real answer of GET /repos/…/releases/latest (v1.1.2; body shortened, uploaders removed).</summary>
    private static string RecordedAnswer() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Services", "Data", "github-releases-latest.json"));

    private static string Release(string tag, bool draft = false, bool prerelease = false) =>
        $$"""{"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":{{(prerelease ? "true" : "false")}}}""";

    [Fact]
    public void Reads_the_tag_of_the_recorded_answer() =>
        Assert.Equal(V112, UpdateChecker.ParseLatestRelease(RecordedAnswer()));

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"tag_name":42}""")]
    [InlineData("""{"tag_name":"nightly"}""")]
    [InlineData("""{"tag_name":"v0.0.0"}""")]
    [InlineData("""{"message":"Not Found","documentation_url":"https://docs.github.com"}""")]
    public void Ignores_unexpected_answers(string json) => Assert.Null(UpdateChecker.ParseLatestRelease(json));

    [Fact]
    public void Ignores_drafts_and_prereleases()
    {
        Assert.Null(UpdateChecker.ParseLatestRelease(Release("v9.0.0", draft: true)));
        Assert.Null(UpdateChecker.ParseLatestRelease(Release("v9.0.0", prerelease: true)));
        Assert.Equal(new ReleaseVersion(9, 0, 0), UpdateChecker.ParseLatestRelease(Release("v9.0.0")));
    }

    [Fact]
    public async Task Newer_release_is_an_update()
    {
        _handler.Respond(HttpStatusCode.OK, RecordedAnswer());

        var result = await _checker.CheckAsync(V111, Ct);

        Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
        Assert.Equal(V112, result.Latest);
    }

    [Theory]
    [InlineData(1, 1, 2)]
    [InlineData(1, 2, 0)] // a build newer than the latest release (not released yet)
    public async Task Same_or_newer_app_is_up_to_date(int major, int minor, int patch)
    {
        _handler.Respond(HttpStatusCode.OK, RecordedAnswer());

        var result = await _checker.CheckAsync(new ReleaseVersion(major, minor, patch), Ct);

        Assert.Equal(UpdateCheckStatus.UpToDate, result.Status);
        Assert.Equal(V112, result.Latest);
    }

    [Fact]
    public async Task Sends_one_get_with_the_headers_GitHub_asks_for()
    {
        _handler.Respond(HttpStatusCode.OK, RecordedAnswer());

        await _checker.CheckAsync(V111, Ct);

        var request = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(UpdateChecker.LatestReleaseApiUrl, request.RequestUri!.ToString());
        Assert.Null(request.Content);
        var userAgent = Assert.Single(request.Headers.UserAgent);
        Assert.Equal("WirelessBatteryMonitor", userAgent.Product!.Name);
        Assert.Equal("1.1.1-dev.3", userAgent.Product.Version);
        Assert.Contains(request.Headers.Accept, a => a.MediaType == "application/vnd.github+json");
        Assert.True(request.Headers.Contains("X-GitHub-Api-Version"));
        Assert.Empty(request.Headers.IfNoneMatch);
    }

    [Fact]
    public async Task Sends_the_etag_again_and_reuses_the_answer_on_304()
    {
        _handler.Respond(HttpStatusCode.OK, RecordedAnswer(), etag: "\"abc123\"");
        _handler.Respond(HttpStatusCode.NotModified);

        await _checker.CheckAsync(V111, Ct);
        var second = await _checker.CheckAsync(V111, Ct);

        Assert.Equal("\"abc123\"", Assert.Single(_handler.Requests[1].Headers.IfNoneMatch).Tag);
        Assert.Equal(UpdateCheckStatus.UpdateAvailable, second.Status);
        Assert.Equal(V112, second.Latest);
    }

    [Fact]
    public async Task A_304_without_an_earlier_answer_fails()
    {
        _handler.Respond(HttpStatusCode.NotModified);

        Assert.Equal(UpdateCheckStatus.Failed, (await _checker.CheckAsync(V111, Ct)).Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)] // rate limit
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.NotFound)] // no release yet
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Error_answers_fail_quietly(HttpStatusCode status)
    {
        _handler.Respond(status, """{"message":"API rate limit exceeded"}""");

        var result = await _checker.CheckAsync(V111, Ct);

        Assert.Equal(UpdateCheckStatus.Failed, result.Status);
        Assert.Null(result.Latest);
    }

    [Fact]
    public async Task Offline_fails_quietly()
    {
        _handler.Throw(new HttpRequestException("No such host is known."));

        Assert.Equal(UpdateCheckStatus.Failed, (await _checker.CheckAsync(V111, Ct)).Status);
    }

    [Fact]
    public async Task Timeout_fails_quietly()
    {
        // HttpClient reports its own timeout as a TaskCanceledException.
        _handler.Throw(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout."));

        Assert.Equal(UpdateCheckStatus.Failed, (await _checker.CheckAsync(V111, Ct)).Status);
    }

    [Fact]
    public async Task Garbage_answer_fails_quietly()
    {
        _handler.Respond(HttpStatusCode.OK, "<html>captive portal</html>");

        Assert.Equal(UpdateCheckStatus.Failed, (await _checker.CheckAsync(V111, Ct)).Status);
    }

    [Fact]
    public async Task A_build_without_tag_does_not_ask()
    {
        var result = await _checker.CheckAsync(default, Ct);

        Assert.Equal(UpdateCheckStatus.Skipped, result.Status);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public void Release_page_points_to_the_tag() =>
        Assert.Equal(
            "https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases/tag/v1.1.2",
            UpdateChecker.ReleasePage(V112).ToString());
}
