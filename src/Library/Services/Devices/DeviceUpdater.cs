using System.Runtime.InteropServices;
using System.Text.Json;
using Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;
using Wireless_Battery_Monitor_Widget.Services.Updates;

namespace Wireless_Battery_Monitor_Widget.Services.Devices;

/// <summary>How "Geräte aktualisieren" ended.</summary>
public enum DeviceUpdateStatus
{
    /// <summary>A newer device state was fetched and is in use.</summary>
    Updated,

    /// <summary>There is no newer one.</summary>
    UpToDate,

    /// <summary>There is a newer one, but only for a newer version of the app.</summary>
    NeedsNewerApp,

    /// <summary>Offline, a broken download, or a program that does not run; the devices are read as before.</summary>
    Failed,
}

/// <summary>
/// <c>DevicesUpdateButton</c>: fetches the newest device state without an update of the app. A device state is a
/// build of the helper program that reads the devices (<see cref="DeviceProgram"/>), made by this repository's
/// workflow devices.yml from a fixed BatteryHub commit and published as release "devices-&lt;version&gt;". The
/// download is checked like an app update (<see cref="VerifiedDownload"/>) and used at once; the app itself never
/// gets anything from the BatteryHub repository. Only runs on the button press. Used on the UI thread.
/// </summary>
/// <param name="api">A client for GitHub's API (<see cref="UpdateChecker.ConfigureClient"/>).</param>
/// <param name="download">A client for the download (<see cref="UpdateInstaller.ConfigureDownloadClient"/>).</param>
public sealed class DeviceUpdater(
    HttpClient api, HttpClient download, DeviceReaderHost host, DevicePrograms programs, Architecture architecture)
{
    internal const string TagPrefix = "devices-";

    /// <summary>Newest first; the releases of the app are among them.</summary>
    internal const string ReleasesApiUrl = UpdateChecker.ReleaseApiBaseUrl + "?per_page=100";

    private Task<DeviceUpdateStatus>? _running;

    /// <summary>It started, went on or ended.</summary>
    public event EventHandler? StateChanged;

    public bool IsRunning => _running is { IsCompleted: false };

    /// <summary>How the last run of this session ended; null before the first and while one runs.</summary>
    public DeviceUpdateStatus? LastStatus { get; private set; }

    /// <summary>Never throws. A second call while it runs joins the first.</summary>
    public Task<DeviceUpdateStatus> UpdateAsync() => IsRunning ? _running! : _running = RunAsync();

    private async Task<DeviceUpdateStatus> RunAsync()
    {
        LastStatus = null;
        StateChanged?.Invoke(this, EventArgs.Empty);
        DeviceUpdateStatus status;
        try
        {
            status = await Task.Run(FetchNewestAsync);
        }
        catch (Exception ex)
        {
            UpdateLog.Fail($"Device update failed: {ex.Message}");
            status = DeviceUpdateStatus.Failed;
        }
        LastStatus = status;
        _running = Task.FromResult(status); // before the event, so that the panel shows the end state
        StateChanged?.Invoke(this, EventArgs.Empty);
        return status;
    }

    private async Task<DeviceUpdateStatus> FetchNewestAsync()
    {
        var current = (await host.GetInfoAsync().ConfigureAwait(false))?.Version;
        using var response = await api.GetAsync(new Uri(ReleasesApiUrl)).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var newer = ParseReleases(await response.Content.ReadAsStringAsync().ConfigureAwait(false))
            .Where(r => current is null || r.Version > current)
            .OrderByDescending(r => r.Version)
            .ToList();
        if (newer.Count == 0) return DeviceUpdateStatus.UpToDate;
        foreach (var (version, assets) in newer)
            if (ReleaseInfo.ArchitectureName(architecture) is { } arch
                && assets.FirstOrDefault(a => a.Name == DevicePrograms.AssetName(version, arch)) is { } asset)
                return await InstallAsync(version, asset).ConfigureAwait(false);
        return DeviceUpdateStatus.NeedsNewerApp;
    }

    private async Task<DeviceUpdateStatus> InstallAsync(Version version, ReleaseAsset asset)
    {
        Directory.CreateDirectory(programs.DownloadDir);
        string path = programs.DownloadPath(version);
        string part = path + ".part"; // not a program yet: DevicePrograms.Find does not see it
        if (await VerifiedDownload.SaveAsync(download, asset, part, progress: null, default).ConfigureAwait(false) is not null)
            return DeviceUpdateStatus.Failed; // logged there
        File.Move(part, path, overwrite: true);

        var info = await host.SwitchToNewestAsync().ConfigureAwait(false);
        if (info?.Version != version)
        {
            UpdateLog.Fail($"Device state {version} does not run here; back to {info?.Version}");
            DevicePrograms.TryDelete(path);
            return DeviceUpdateStatus.Failed;
        }
        UpdateLog.Write($"Device state {version} in use");
        return DeviceUpdateStatus.Updated;
    }

    /// <summary>The device states of a /releases answer.</summary>
    internal static IEnumerable<(Version Version, List<ReleaseAsset> Assets)> ParseReleases(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) yield break;
        foreach (var release in doc.RootElement.EnumerateArray())
        {
            if (release.TryGetProperty("tag_name", out var tag) && tag.GetString() is { } name
                && name.StartsWith(TagPrefix, StringComparison.Ordinal)
                && Version.TryParse(name[TagPrefix.Length..], out var version))
                yield return (version, ReleaseInfo.ParseAssets(release));
        }
    }
}
