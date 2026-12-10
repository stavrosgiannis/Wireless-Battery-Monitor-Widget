using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Wireless_Battery_Monitor_Widget.Services.Updates;

/// <summary>How a check ended.</summary>
public enum UpdateCheckStatus
{
    /// <summary>The latest release is newer than the running app.</summary>
    UpdateAvailable,

    /// <summary>The running app is the latest release (or newer, e.g. a dev build).</summary>
    UpToDate,

    /// <summary>Offline, timeout, rate limit, unexpected answer: try again later.</summary>
    Failed,

    /// <summary>The app was built without a version tag (0.0.0-dev): nothing to compare with.</summary>
    Skipped,
}

/// <param name="Latest">The latest release's version; null when the check failed or was skipped.</param>
public sealed record UpdateCheckResult(UpdateCheckStatus Status, ReleaseVersion? Latest = null);

/// <summary>
/// Asks GitHub for the repository's latest release (drafts and pre-releases are never "latest") and
/// compares its tag with the running version. One unauthenticated GET; nothing is sent but the request
/// itself. The ETag of the last answer is sent along, so an unchanged release costs GitHub nothing
/// (304, not counted against the 60 requests per hour). Never throws: every failure is
/// <see cref="UpdateCheckStatus.Failed"/>.
/// </summary>
public sealed class UpdateChecker(HttpClient http)
{
    public const string LatestReleaseApiUrl =
        "https://api.github.com/repos/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases/latest";

    public const string ReleasesPageUrl =
        "https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget/releases";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _etag;
    private ReleaseVersion? _cachedLatest;

    /// <summary>The page of one release, e.g. ".../releases/tag/v1.2.3".</summary>
    public static Uri ReleasePage(ReleaseVersion version) => new($"{ReleasesPageUrl}/tag/v{version}");

    /// <summary>The headers GitHub asks API clients to send (it rejects requests without a User-Agent).</summary>
    public static void ConfigureClient(HttpClient client, string appVersion)
    {
        client.Timeout = TimeSpan.FromSeconds(20);
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("WirelessBatteryMonitor", Sanitize(appVersion)));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
    }

    public async Task<UpdateCheckResult> CheckAsync(ReleaseVersion current, CancellationToken cancellationToken = default)
    {
        if (current.IsUnknown) return new(UpdateCheckStatus.Skipped);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var latest = await FetchLatestAsync(cancellationToken).ConfigureAwait(false);
            if (latest is not { } version) return new(UpdateCheckStatus.Failed);
            return new(version > current ? UpdateCheckStatus.UpdateAvailable : UpdateCheckStatus.UpToDate, version);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<ReleaseVersion?> FetchLatestAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
            if (_etag is not null && _cachedLatest is not null && EntityTagHeaderValue.TryParse(_etag, out var tag))
                request.Headers.IfNoneMatch.Add(tag);

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
                .ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotModified) return _cachedLatest;
            if (!response.IsSuccessStatusCode)
            {
                Debug.WriteLine($"[Updates] GitHub answered {(int)response.StatusCode}");
                return null;
            }

            string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (ParseLatestRelease(json) is not { } version) return null;
            _cachedLatest = version;
            _etag = response.Headers.ETag?.ToString();
            return version;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException
                                       && !cancellationToken.IsCancellationRequested)
        {
            Debug.WriteLine($"[Updates] Check failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// The version in "tag_name" of a /releases/latest answer; null for anything unexpected (no JSON,
    /// a draft or pre-release, a tag that is not v1.2.3).
    /// </summary>
    public static ReleaseVersion? ParseLatestRelease(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (IsTrue(root, "draft") || IsTrue(root, "prerelease")) return null;
            if (!root.TryGetProperty("tag_name", out var tagName) || tagName.ValueKind != JsonValueKind.String) return null;
            return ReleaseVersion.TryParse(tagName.GetString(), out var version) && !version.IsUnknown ? version : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsTrue(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    // A product version token may not contain spaces or separators.
    private static string Sanitize(string version)
    {
        var chars = version.Where(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-').ToArray();
        return chars.Length == 0 ? "0" : new string(chars);
    }
}
