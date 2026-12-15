using System.Runtime.CompilerServices;
using Microsoft.Extensions.Time.Testing;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;
using Wireless_Battery_Monitor_Widget.Services.Updates;

namespace Wireless_Battery_Monitor_Widget.Tests.Core;

/// <summary>The code under test logs through <see cref="AppLog.Default"/> and <see cref="UpdateLog"/>: during the
/// tests that goes to a temporary folder, never to the developer's %LOCALAPPDATA%.</summary>
internal static class TestLogs
{
    public static string Folder { get; } = Path.Combine(Path.GetTempPath(), "wbm-test-logs-" + Environment.ProcessId);

    [ModuleInitializer]
    internal static void RedirectLogs()
    {
        AppLog.Default = new AppLog(Path.Combine(Folder, "app.log"));
        UpdateLog.Log = new AppLog(Path.Combine(Folder, "update.log"), 64 * 1024);
    }
}

public sealed class AppLogTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wbm-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 15, 10, 11, 12, 345, TimeSpan.Zero));

    private string LogPath => Path.Combine(_folder, "sub", "app.log");

    public AppLogTests() => _clock.SetLocalTimeZone(TimeZoneInfo.Utc);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Line_has_timestamp_level_and_category_and_the_folder_is_created()
    {
        var log = new AppLog(LogPath, clock: _clock);
        log.Write(LogLevel.Warning, "Bluetooth", "GATT read failed");
        log.Write(LogLevel.Info, "App", "started");

        Assert.Equal(
            ["2026-12-15 10:11:12.345 +00:00 WARN  [Bluetooth] GATT read failed",
             "2026-12-15 10:11:12.345 +00:00 INFO  [App] started"],
            File.ReadAllLines(LogPath));
    }

    [Fact]
    public void Multi_line_messages_are_indented_so_each_entry_starts_with_a_timestamp()
    {
        string line = AppLog.Format(_clock.GetLocalNow(), LogLevel.Error, "App", "boom\r\n   at A()\n   at B()\n");
        Assert.Equal(
            $"2026-12-15 10:11:12.345 +00:00 ERROR [App] boom{Environment.NewLine}       at A(){Environment.NewLine}       at B()",
            line);
    }

    [Fact]
    public void Trace_lines_never_reach_the_file()
    {
        var log = new AppLog(LogPath, clock: _clock);
        log.Write(LogLevel.Trace, "Logitech", "read (poll): 2 device(s)");
        Assert.False(File.Exists(LogPath));
    }

    [Fact]
    public void Full_file_rolls_over_to_one_old_file()
    {
        var log = new AppLog(LogPath, maxBytes: 200, clock: _clock);
        for (int i = 0; i < 20; i++) log.Write(LogLevel.Info, "Test", $"line {i:00}");

        Assert.True(new FileInfo(LogPath).Length <= 200);
        Assert.True(new FileInfo(log.OldFilePath).Length <= 200);
        Assert.Equal(Path.Combine(_folder, "sub", "app.old.log"), log.OldFilePath);
        Assert.Single(Directory.GetFiles(Path.Combine(_folder, "sub"), "*.old.log"));
        // The newest line is in the current file, the lines before it continue in the old one.
        Assert.EndsWith("line 19", File.ReadAllLines(LogPath)[^1]);
        var tail = log.ReadTail(5);
        Assert.Equal(["line 15", "line 16", "line 17", "line 18", "line 19"], tail.Select(l => l[^7..]));
    }

    [Fact]
    public void A_line_longer_than_the_limit_is_still_written()
    {
        var log = new AppLog(LogPath, maxBytes: 10, clock: _clock);
        log.Write(LogLevel.Error, "Test", new string('x', 100));
        Assert.Contains(new string('x', 100), File.ReadAllText(LogPath));
    }

    [Fact]
    public void Read_tail_of_a_missing_log_is_empty()
    {
        Assert.Empty(new AppLog(LogPath).ReadTail(50));
    }

    [Fact]
    public void Never_throws_when_the_log_cannot_be_written()
    {
        // The "folder" of the log is a file: creating it and writing fail.
        Directory.CreateDirectory(_folder);
        string blocker = Path.Combine(_folder, "blocker");
        File.WriteAllText(blocker, "");
        var log = new AppLog(Path.Combine(blocker, "app.log"), clock: _clock);

        log.Write(LogLevel.Error, "Test", "lost");
        Assert.Empty(log.ReadTail(10));
    }

    [Fact]
    public void Never_throws_when_the_clock_fails()
    {
        var log = new AppLog(LogPath, clock: new ThrowingClock());
        log.Write(LogLevel.Error, "Test", "lost");
        Assert.False(File.Exists(LogPath));
    }

    [Fact]
    public async Task Parallel_writers_lose_no_line()
    {
        var log = new AppLog(LogPath, clock: _clock);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(t => Task.Run(() =>
        {
            for (int i = 0; i < 50; i++) log.Write(LogLevel.Info, "Test", $"{t}/{i}");
        })));
        Assert.Equal(400, File.ReadAllLines(LogPath).Length);
    }

    [Fact]
    public void Static_helpers_write_to_the_default_log()
    {
        string marker = Guid.NewGuid().ToString("N");
        AppLog.Warn("Test", marker);
        Assert.Contains(AppLog.Default.ReadTail(200), l => l.EndsWith($"WARN  [Test] {marker}", StringComparison.Ordinal));
        Assert.StartsWith(TestLogs.Folder, AppLog.Default.FilePath);
    }

    [Fact]
    public void Update_log_failures_are_errors_in_update_log()
    {
        string marker = Guid.NewGuid().ToString("N");
        UpdateLog.Fail(marker);
        Assert.Contains(UpdateLog.Log.ReadTail(200), l => l.EndsWith($"ERROR [Updates] {marker}", StringComparison.Ordinal));
        Assert.EndsWith("update.log", UpdateLog.FilePath);
    }

    private sealed class ThrowingClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => throw new InvalidOperationException("clock broken");
    }
}
