using System.Diagnostics;
using System.Globalization;

namespace Wireless_Battery_Monitor_Widget.Services.Updates;

/// <summary>
/// The second half of a portable update (see <see cref="PortableUpdate"/>): the new version's exe,
/// started from <c>.update\app</c> with <see cref="ApplyArgument"/> before the old app quits. It runs
/// without any window, before WinUI starts (Program.Main), so it can replace the files of the old version.
/// <para>
/// The command line is the contract between the old and the new version: an app of today starts the
/// helper of a later release, so keep these arguments working.
/// </para>
/// </summary>
public static class UpdateHelper
{
    /// <summary>Runs the helper: <c>--apply-update --pid N --app-dir "C:\…" --exe "Name.exe"</c>.</summary>
    public const string ApplyArgument = "--apply-update";

    /// <summary>Given by the helper to the new version: it writes the start marker and cleans up.</summary>
    public const string UpdatedArgument = "--updated";

    /// <summary>Given by the helper to the old version after a failed update (the old files are back).</summary>
    public const string FailedArgument = "--update-failed";

    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(60);

    public sealed record Request(int ProcessId, string AppDir, string ExeName);

    /// <summary>The helper's arguments, for <see cref="ProcessStartInfo.ArgumentList"/>.</summary>
    public static IReadOnlyList<string> BuildArguments(Request request) =>
    [
        ApplyArgument,
        "--pid", request.ProcessId.ToString(CultureInfo.InvariantCulture),
        "--app-dir", request.AppDir,
        "--exe", request.ExeName,
    ];

    /// <summary>The request in a helper command line (without the exe itself); null when it is none.</summary>
    public static Request? ParseArguments(IReadOnlyList<string> args)
    {
        if (args.Count == 0 || args[0] != ApplyArgument) return null;
        int? pid = null;
        string? appDir = null, exe = null;
        for (int i = 1; i + 1 < args.Count; i += 2)
        {
            switch (args[i])
            {
                case "--pid" when int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int p): pid = p; break;
                case "--app-dir": appDir = args[i + 1]; break;
                case "--exe": exe = args[i + 1]; break;
            }
        }
        // The exe is a bare file name next to the app, never a path.
        if (pid is null || string.IsNullOrWhiteSpace(appDir) || !Path.IsPathFullyQualified(appDir)
            || string.IsNullOrWhiteSpace(exe) || exe != Path.GetFileName(exe)
            || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            return null;
        return new Request(pid.Value, appDir, exe);
    }

    /// <summary>
    /// True when the process was started as the helper; then <paramref name="exitCode"/> is its result, a
    /// <see cref="HelperExitCode"/>.
    /// </summary>
    public static bool TryRun(string[] commandLine, out int exitCode)
    {
        exitCode = 0;
        var args = commandLine.Skip(1).ToList(); // [0] is the exe
        if (args.Count == 0 || args[0] != ApplyArgument) return false;
        var request = ParseArguments(args);
        if (request is null)
        {
            UpdateLog.Fail("Helper started with invalid arguments.");
            exitCode = (int)HelperExitCode.InvalidArguments;
            return true;
        }
        exitCode = (int)Run(request);
        return true;
    }

    private static HelperExitCode Run(Request request)
    {
        var update = new PortableUpdate(request.AppDir);
        string exe = Path.Combine(update.AppDir, request.ExeName);
        UpdateLog.Write($"Helper: updating {update.AppDir}");

        if (!WaitForExit(request.ProcessId))
        {
            // The old app still runs: nothing was changed, it keeps working.
            UpdateLog.Fail("Helper: the app did not quit, update cancelled.");
            return HelperExitCode.AppDidNotQuit;
        }

        try
        {
            update.Apply();
        }
        catch (Exception ex)
        {
            UpdateLog.Fail($"Helper: replacing the files failed, old version restored: {ex}");
            Start(exe, FailedArgument)?.Dispose();
            return HelperExitCode.ReplaceFailed;
        }

        UpdateLog.Write("Helper: files replaced, starting the new version.");
        using var started = Start(exe, UpdatedArgument);
        if (started is null || !WaitForStart(started, update))
        {
            UpdateLog.Fail("Helper: the new version did not start, restoring the old one.");
            try
            {
                update.RollBack();
            }
            catch (Exception ex)
            {
                UpdateLog.Fail($"Helper: restoring failed, the old files are in {update.BackupDir}: {ex}");
                return HelperExitCode.RollBackFailed;
            }
            Start(exe, FailedArgument)?.Dispose();
            return HelperExitCode.NewVersionDidNotStart;
        }

        UpdateLog.Write("Helper: done.");
        return HelperExitCode.Success;
    }

    private static bool WaitForExit(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.WaitForExit(ExitTimeout);
        }
        catch (ArgumentException)
        {
            return true; // already gone
        }
    }

    /// <summary>True once the new version wrote its marker; false when it ended before that.</summary>
    private static bool WaitForStart(Process process, PortableUpdate update)
    {
        var deadline = DateTime.UtcNow + StartTimeout;
        while (DateTime.UtcNow < deadline)
        {
            if (update.HasStarted) return true;
            if (process.WaitForExit(250)) return update.HasStarted;
        }
        // Still running but slow (e.g. a busy PC): keep the new version.
        return true;
    }

    private static Process? Start(string exe, string argument)
    {
        try
        {
            var info = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exe)!,
            };
            info.ArgumentList.Add(argument);
            return Process.Start(info);
        }
        catch (Exception ex)
        {
            UpdateLog.Fail($"Helper: starting {exe} failed: {ex.Message}");
            return null;
        }
    }
}

/// <summary>
/// The update helper's process exit code. Nobody waits for the helper, so it is only seen when debugging an update;
/// the numbers are the ones earlier versions returned, keep them.
/// </summary>
public enum HelperExitCode
{
    /// <summary>The new version runs.</summary>
    Success = 0,
    /// <summary>The command line was not a valid helper request; nothing was changed.</summary>
    InvalidArguments = 2,
    /// <summary>The old app did not quit in time; nothing was changed and it keeps running.</summary>
    AppDidNotQuit = 3,
    /// <summary>Replacing the files failed; the old version was restored and started again.</summary>
    ReplaceFailed = 4,
    /// <summary>The new version did not start; the old version was restored and started again.</summary>
    NewVersionDidNotStart = 5,
    /// <summary>The new version did not start and restoring the old one failed: its files are in the backup folder.</summary>
    RollBackFailed = 6,
}
