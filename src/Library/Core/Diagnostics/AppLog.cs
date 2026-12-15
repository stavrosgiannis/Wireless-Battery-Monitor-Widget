using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Wireless_Battery_Monitor_Widget.Core.Diagnostics;

/// <summary>How much a log line matters. <see cref="Trace"/> lines are only for the debugger.</summary>
public enum LogLevel
{
    /// <summary>Chatty traces (every read, every event): Debug output of Debug builds only, never the file,
    /// so a Release build does not write the disk on every battery event.</summary>
    Trace,
    Info,
    Warning,
    Error,
}

/// <summary>
/// The app's log: %LOCALAPPDATA%\WirelessBatteryMonitor\app.log (next to settings.json and update.log).
/// <para>
/// <c>Debug.WriteLine</c> is compiled out of Release builds, so before this every catch that "logged" was
/// silent for users. Each line goes to the Debug output as before and, from <see cref="LogLevel.Info"/> up,
/// to the file: <c>2026-12-15 10:11:12.345 +01:00 WARN  [Bluetooth] message</c>.
/// </para>
/// <para>
/// The file is capped: when a line would push it past the size limit, it is renamed to app.old.log (replacing
/// the previous one) and a new file is started, so at most twice the limit stays on disk. Writing is serialized
/// by a lock; the file is opened per line with shared access, so a second process (the update helper) can write
/// the same file. Logging never throws: a log that cannot be written (disk full, folder not writable,
/// antivirus holding the file) is skipped, the line still reaches the Debug output.
/// </para>
/// </summary>
public sealed class AppLog
{
    /// <summary>Large enough for days of warnings, small enough to attach to an issue.</summary>
    public const long DefaultMaxBytes = 256 * 1024;

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly Lock _lock = new();
    private readonly long _maxBytes;
    private readonly TimeProvider _clock;

    /// <summary>The app's folder in LocalAppData (redirected into the package for the MSIX build).</summary>
    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WirelessBatteryMonitor");

    /// <summary>The log the static helpers write to. Tests point it at a temporary file.</summary>
    public static AppLog Default { get; internal set; } = new(Path.Combine(Folder, "app.log"));

    /// <param name="filePath">The log file; its folder is created on the first line.</param>
    /// <param name="maxBytes">Rollover size of one file.</param>
    /// <param name="clock">Time of the lines; <see cref="TimeProvider.System"/> when null.</param>
    internal AppLog(string filePath, long maxBytes = DefaultMaxBytes, TimeProvider? clock = null)
    {
        FilePath = filePath;
        OldFilePath = Path.Combine(
            Path.GetDirectoryName(filePath) ?? "",
            Path.GetFileNameWithoutExtension(filePath) + ".old" + Path.GetExtension(filePath));
        _maxBytes = maxBytes;
        _clock = clock ?? TimeProvider.System;
    }

    public string FilePath { get; }

    /// <summary>The previous file after a rollover (app.log → app.old.log).</summary>
    public string OldFilePath { get; }

    /// <summary>Chatty traces: Debug builds' Debug output only (calls vanish from Release builds).</summary>
    [Conditional("DEBUG")]
    public static void Trace(string category, string message) => Default.Write(LogLevel.Trace, category, message);

    public static void Info(string category, string message) => Default.Write(LogLevel.Info, category, message);

    public static void Warn(string category, string message) => Default.Write(LogLevel.Warning, category, message);

    public static void Error(string category, string message) => Default.Write(LogLevel.Error, category, message);

    /// <summary>Writes one line. Never throws.</summary>
    public void Write(LogLevel level, string category, string message)
    {
        try
        {
            var now = _clock.GetLocalNow();
            Debug.WriteLine($"{now:HH:mm:ss.fff} [{category}] {message}");
            if (level == LogLevel.Trace) return;

            string line = Format(now, level, category, message) + Environment.NewLine;
            lock (_lock) Append(line);
        }
        catch (Exception ex)
        {
            // A broken log must never take the app down (also not a bad format string or a closed stream).
            Debug.WriteLine($"[AppLog] Writing {FilePath} failed: {ex.Message}");
        }
    }

    /// <summary>"2026-12-15 10:11:12.345 +01:00 WARN  [Bluetooth] message"; line breaks of the message
    /// (exception stack traces) are kept, indented, so every new entry still starts with a timestamp.</summary>
    internal static string Format(DateTimeOffset time, LogLevel level, string category, string message)
    {
        string tag = level switch
        {
            LogLevel.Trace => "TRACE",
            LogLevel.Info => "INFO ",
            LogLevel.Warning => "WARN ",
            _ => "ERROR",
        };
        string body = message.ReplaceLineEndings(Environment.NewLine + "    ").TrimEnd();
        return string.Create(CultureInfo.InvariantCulture, $"{time:yyyy-MM-dd HH:mm:ss.fff zzz} {tag} [{category}] {body}");
    }

    /// <summary>The last <paramref name="count"/> lines of the log (the old file first if the current one is
    /// shorter); empty when there is no log. Never throws.</summary>
    public IReadOnlyList<string> ReadTail(int count)
    {
        try
        {
            lock (_lock)
            {
                var lines = new List<string>();
                foreach (string path in new[] { OldFilePath, FilePath })
                {
                    if (!File.Exists(path)) continue;
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var reader = new StreamReader(stream, Utf8NoBom);
                    while (reader.ReadLine() is { } line) lines.Add(line);
                }
                return lines.Count <= count ? lines : lines.GetRange(lines.Count - count, count);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[AppLog] Reading {FilePath} failed: {ex.Message}");
            return [];
        }
    }

    private void Append(string line)
    {
        byte[] bytes = Utf8NoBom.GetBytes(line);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
            if (WouldOverflow(bytes.Length)) RollOver();
            using var stream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            stream.Write(bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Debug.WriteLine($"[AppLog] Writing {FilePath} failed: {ex.Message}");
        }
    }

    private bool WouldOverflow(int adding)
    {
        var info = new FileInfo(FilePath);
        return info.Exists && info.Length > 0 && info.Length + adding > _maxBytes;
    }

    /// <summary>app.log → app.old.log. When another process holds the file and the rename fails, the line is
    /// still appended (the next line tries again); the file only grows past the limit until then.</summary>
    private void RollOver()
    {
        try
        {
            File.Move(FilePath, OldFilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[AppLog] Rollover of {FilePath} failed: {ex.Message}");
        }
    }
}
