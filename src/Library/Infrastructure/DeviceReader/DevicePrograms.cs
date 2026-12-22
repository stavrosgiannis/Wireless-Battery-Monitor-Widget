using System.Text.RegularExpressions;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;

/// <summary>One build of the helper program that reads the devices (native/device-reader).</summary>
/// <param name="Version">
/// The device state it holds: the time of its BatteryHub commit in UTC as year.month.day.hhmm, so a newer state
/// always has the higher version.
/// </param>
public sealed record DeviceProgram(Version Version, string Path);

/// <summary>
/// The helper programs on this PC: the one that came with the app, and newer ones the user fetched since
/// ("Geräte aktualisieren"). The version is in the file name, and so is the protocol, so that an app never starts
/// a program it does not understand.
/// </summary>
/// <param name="bundledDir">In the app's folder; read-only for the installed (MSIX) app.</param>
/// <param name="downloadDir">In the user's app data; may not exist yet.</param>
public sealed partial class DevicePrograms(string bundledDir, string downloadDir)
{
    /// <summary>The version of the line protocol the app speaks; PROTOCOL in native/device-reader/src/reply.rs.</summary>
    public const int Protocol = 1;

    private const string NamePrefix = "WirelessBatteryMonitor.Devices-p";

    public string DownloadDir { get; } = downloadDir;

    /// <summary>Newest first; of two with the same version the bundled one.</summary>
    public IReadOnlyList<DeviceProgram> Find() =>
        [.. In(bundledDir).Concat(In(DownloadDir)).OrderByDescending(p => p.Version)]; // a stable sort

    public string DownloadPath(Version version) => Path.Combine(DownloadDir, $"{NamePrefix}{Protocol}-{version}.exe");

    /// <summary>The name of the download for a processor architecture ("x64", "arm64") on the GitHub release.</summary>
    public static string AssetName(Version version, string architecture) =>
        $"{NamePrefix}{Protocol}-{version}-win-{architecture}.exe";

    /// <summary>Deletes the fetched programs that <paramref name="inUse"/> replaced, be it a newer one or an app update.</summary>
    public void DeleteDownloadsReplacedBy(DeviceProgram inUse)
    {
        foreach (var old in In(DownloadDir).Where(p => p.Version <= inUse.Version && p.Path != inUse.Path).ToList())
            TryDelete(old.Path);
    }

    public static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("Devices", $"{Path.GetFileName(path)} could not be deleted: {ex.Message}");
        }
    }

    private static IEnumerable<DeviceProgram> In(string dir)
    {
        if (!Directory.Exists(dir)) yield break;
        foreach (string file in Directory.EnumerateFiles(dir, NamePrefix + "*.exe"))
        {
            var match = NamePattern().Match(Path.GetFileName(file));
            if (match.Success && match.Groups[1].Value == $"{Protocol}" && Version.TryParse(match.Groups[2].Value, out var version))
                yield return new(version, file);
        }
    }

    [GeneratedRegex(@"^WirelessBatteryMonitor\.Devices-p(\d+)-(\d+\.\d+\.\d+\.\d+)\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex NamePattern();
}
