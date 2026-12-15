using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Services.Updates;

/// <summary>
/// The log of the update check, download and install: %LOCALAPPDATA%\WirelessBatteryMonitor\update.log (next to
/// app.log and settings.json). Kept apart from <see cref="AppLog.Default"/> so the few lines of a self-update
/// (written by the app and by the helper process, <see cref="UpdateHelper"/>) are not pushed out by device
/// warnings; it is an <see cref="AppLog"/> of its own (same format, size cap and rollover, never throws).
/// Every updater class writes here, failures included.
/// </summary>
public static class UpdateLog
{
    private const string Category = "Updates";
    private const long MaxBytes = 64 * 1024;

    /// <summary>The log behind <see cref="Write"/>. Tests point it at a temporary file.</summary>
    internal static AppLog Log { get; set; } = new(Path.Combine(AppLog.Folder, "update.log"), MaxBytes);

    public static string FilePath => Log.FilePath;

    /// <summary>A step of an update.</summary>
    public static void Write(string line) => Log.Write(LogLevel.Info, Category, line);

    /// <summary>A failed step (check, download, unpacking, install).</summary>
    public static void Fail(string line) => Log.Write(LogLevel.Error, Category, line);
}
