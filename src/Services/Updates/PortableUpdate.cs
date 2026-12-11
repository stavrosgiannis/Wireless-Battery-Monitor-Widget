using System.Diagnostics;
using System.IO.Compression;

namespace Wireless_Battery_Monitor_Widget.Services.Updates;

/// <summary>
/// Replaces the files of the portable app (the unpacked ZIP) with those of a new release. Settings are
/// not touched: they live in %LOCALAPPDATA%\WirelessBatteryMonitor, outside the app's folder.
/// <list type="number">
/// <item>The running app downloads the ZIP into <c>.update</c> in its own folder (so a folder the user
/// cannot write to fails before anything changed) and unpacks it to <c>.update\app</c> (<see cref="Stage"/>).</item>
/// <item>It starts the new exe from there as the helper (<see cref="UpdateHelper"/>) and quits. The helper
/// waits for it to end, then <see cref="Apply"/>: each top-level file or folder of the new version is
/// moved from the app folder into <c>.update-backup</c> and the new one copied in its place. Anything
/// else in the folder (files the user keeps there) is left alone, and the folder itself keeps its path,
/// so the autostart entry and shortcuts still work.</item>
/// <item>The helper starts the new version. Should it end without having started up,
/// <see cref="RollBack"/> puts the old files back. Otherwise the new version removes both folders
/// (<see cref="CleanUp"/>).</item>
/// </list>
/// </summary>
public sealed class PortableUpdate
{
    public const string WorkDirName = ".update";
    public const string BackupDirName = ".update-backup";
    private const string StartedMarkerName = "started";

    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(500);
    private const int Attempts = 20; // a file can stay locked for a moment after the old app ended (virus scanner)

    private readonly Action<TimeSpan> _sleep;

    /// <param name="appDir">The folder of the portable app (where its exe is).</param>
    /// <param name="sleep">Waits between attempts on a locked file; tests pass a no-op.</param>
    public PortableUpdate(string appDir, Action<TimeSpan>? sleep = null)
    {
        AppDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDir));
        _sleep = sleep ?? Thread.Sleep;
    }

    public string AppDir { get; }

    /// <summary>Copies one file of the new version into place; tests replace it to make a copy fail.</summary>
    internal Action<string, string> CopyFile { get; init; } = (from, to) => File.Copy(from, to, overwrite: false);

    /// <summary>Download and unpacked new version (<c>.update</c> in the app folder).</summary>
    public string WorkDir => Path.Combine(AppDir, WorkDirName);

    /// <summary>The unpacked new version; the helper runs from here.</summary>
    public string StagedAppDir => Path.Combine(WorkDir, "app");

    /// <summary>Where the ZIP is downloaded to.</summary>
    public string PackagePath => Path.Combine(WorkDir, "package.zip");

    /// <summary>The replaced files of the old version, until the new one has started.</summary>
    public string BackupDir => Path.Combine(AppDir, BackupDirName);

    /// <summary>Written by the new version once it runs (<see cref="MarkStarted"/>); the helper waits for it.</summary>
    public string StartedMarker => Path.Combine(WorkDir, StartedMarkerName);

    /// <summary>
    /// Creates an empty <see cref="WorkDir"/>. False when the app folder cannot be written to (e.g. under
    /// C:\Program Files): then the update has to be done by hand.
    /// </summary>
    public bool PrepareWorkDir()
    {
        try
        {
            if (Directory.Exists(WorkDir)) Directory.Delete(WorkDir, recursive: true);
            var dir = Directory.CreateDirectory(WorkDir);
            TryHide(dir);
            string probe = Path.Combine(WorkDir, "write-test");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[Updates] App folder not writable: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Unpacks the downloaded (and checked) ZIP to <see cref="StagedAppDir"/>. Throws
    /// <see cref="InvalidDataException"/> when it is no ZIP, would write outside that folder, or has no
    /// <paramref name="exeName"/> at its top.
    /// </summary>
    public void Stage(string zipPath, string exeName)
    {
        if (Directory.Exists(StagedAppDir)) Directory.Delete(StagedAppDir, recursive: true);
        // ExtractToDirectory refuses entries that would land outside the folder ("..\" paths).
        ZipFile.ExtractToDirectory(zipPath, StagedAppDir);
        if (!File.Exists(Path.Combine(StagedAppDir, exeName)))
            throw new InvalidDataException($"The package has no {exeName}.");
        var names = StagedNames();
        if (names.Any(n => IsOwnFolder(n)))
            throw new InvalidDataException("The package contains a reserved folder name.");
    }

    /// <summary>
    /// Swaps the files (run by the helper, after the old app ended). On failure the old files are put
    /// back before the exception is rethrown, so the old version still starts.
    /// </summary>
    public void Apply()
    {
        var names = StagedNames();
        if (names.Count == 0) throw new InvalidOperationException("Nothing staged.");

        if (Directory.Exists(BackupDir)) Directory.Delete(BackupDir, recursive: true);
        TryHide(Directory.CreateDirectory(BackupDir));

        List<string> moved = [];
        List<string> created = [];
        try
        {
            foreach (string name in names)
            {
                string current = Path.Combine(AppDir, name);
                if (!Exists(current)) continue;
                Retry(() => MoveEntry(current, Path.Combine(BackupDir, name)));
                moved.Add(name);
            }
            foreach (string name in names)
            {
                created.Add(name);
                CopyEntry(Path.Combine(StagedAppDir, name), Path.Combine(AppDir, name));
            }
        }
        catch
        {
            Restore(created, moved);
            throw;
        }
    }

    /// <summary>After <see cref="Apply"/>: the new version did not start, so the old files go back.</summary>
    public void RollBack()
    {
        var backedUp = Directory.Exists(BackupDir)
            ? Directory.EnumerateFileSystemEntries(BackupDir).Select(p => Path.GetFileName(p)!).ToList()
            : [];
        Restore(StagedNames(), backedUp);
    }

    /// <summary>The new version tells the helper that it started.</summary>
    public void MarkStarted()
    {
        try
        {
            if (Directory.Exists(WorkDir)) File.WriteAllText(StartedMarker, DateTimeOffset.UtcNow.ToString("O"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[Updates] Writing the start marker failed: {ex.Message}");
        }
    }

    public bool HasStarted => File.Exists(StartedMarker);

    /// <summary>Whether an earlier update left its folders behind.</summary>
    public bool HasLeftovers => Directory.Exists(WorkDir) || Directory.Exists(BackupDir);

    /// <summary>
    /// Removes the download and the old files. False while something is still in use (the helper may
    /// still be running from <see cref="StagedAppDir"/> for a moment): try again later.
    /// </summary>
    public bool CleanUp()
    {
        bool done = true;
        foreach (string dir in new[] { WorkDir, BackupDir })
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine($"[Updates] Clean-up of {dir} failed: {ex.Message}");
                done = false;
            }
        }
        return done;
    }

    private List<string> StagedNames() =>
        Directory.Exists(StagedAppDir)
            ? Directory.EnumerateFileSystemEntries(StagedAppDir).Select(p => Path.GetFileName(p)!).ToList()
            : [];

    private void Restore(IEnumerable<string> created, IEnumerable<string> moved)
    {
        foreach (string name in created)
        {
            string path = Path.Combine(AppDir, name);
            Retry(() => DeleteEntry(path));
        }
        foreach (string name in moved)
        {
            string backup = Path.Combine(BackupDir, name);
            if (Exists(backup)) Retry(() => MoveEntry(backup, Path.Combine(AppDir, name)));
        }
    }

    private void Retry(Action action)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < Attempts)
            {
                _sleep(RetryDelay);
            }
        }
    }

    private static bool IsOwnFolder(string name) =>
        string.Equals(name, WorkDirName, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, BackupDirName, StringComparison.OrdinalIgnoreCase);

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    private static void MoveEntry(string from, string to)
    {
        if (Directory.Exists(from)) Directory.Move(from, to);
        else File.Move(from, to);
    }

    private static void DeleteEntry(string path)
    {
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        else if (File.Exists(path)) File.Delete(path);
    }

    private void CopyEntry(string from, string to)
    {
        if (File.Exists(from))
        {
            CopyFile(from, to);
            return;
        }
        Directory.CreateDirectory(to);
        foreach (string file in Directory.EnumerateFiles(from))
            CopyFile(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (string dir in Directory.EnumerateDirectories(from))
            CopyEntry(dir, Path.Combine(to, Path.GetFileName(dir)));
    }

    private static void TryHide(DirectoryInfo dir)
    {
        try
        {
            if (OperatingSystem.IsWindows()) dir.Attributes |= FileAttributes.Hidden;
        }
        catch (IOException)
        {
        }
    }
}
