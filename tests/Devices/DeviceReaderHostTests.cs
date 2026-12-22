using Microsoft.Extensions.Time.Testing;
using Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;
using Wireless_Battery_Monitor_Widget.Tests.Fakes;
using Wireless_Battery_Monitor_Widget.Tests.Services;

namespace Wireless_Battery_Monitor_Widget.Tests.Devices;

public sealed class DeviceReaderHostTests : IDisposable
{
    private const string Mouse = """{"key":"m","name":"G502 X","kind":"mouse","connection":"receiver","percent":80,"charging":false,"dock":null,"case":null}""";

    private readonly TempFolder _temp = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeDeviceReaders _readers;
    private readonly DeviceReaderHost _host;

    public DeviceReaderHostTests()
    {
        _readers = new(_temp.Path) { Devices = Mouse };
        _host = new(_readers.Programs, _readers.Start, _time);
    }

    public void Dispose()
    {
        _host.Dispose();
        _temp.Dispose();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Starts_the_newest_program_once_and_reads()
    {
        _readers.AddBundled("2026.12.1.0");
        _readers.AddDownload("2026.12.15.2152");

        var devices = await _host.ReadAsync(ReadScope.Full, Ct);
        await _host.ReadAsync(ReadScope.Quick, Ct);

        Assert.Equal(new ReaderDevice("m", "G502 X", "mouse", "receiver", 80, false), Assert.Single(devices!));
        Assert.Equal([FakeDeviceReaders.FileName("2026.12.15.2152")], _readers.Started);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 21, 52, 0, TimeSpan.Zero), _host.Current!.Value.Info.ChangedAt);
        Assert.Equal("Logitech", Assert.Single(_host.Current!.Value.Info.Families).Name);
    }

    [Fact]
    public async Task The_first_read_of_a_program_is_a_full_one_whatever_was_asked()
    {
        _readers.AddBundled("2026.12.1.0");

        await _host.ReadAsync(ReadScope.Quick, Ct);
        await _host.ReadAsync(ReadScope.Quick, Ct);
        await _host.ReadAsync(ReadScope.Full, Ct);

        Assert.Equal(["rescan", "quick", "read"], _readers.Commands);
    }

    [Fact]
    public async Task A_program_that_does_not_answer_is_passed_over()
    {
        _readers.AddBundled("2026.12.1.0");
        _readers.AddDownload("2026.12.15.2152");
        _readers.Broken.Add(FakeDeviceReaders.FileName("2026.12.15.2152"));

        Assert.NotNull(await _host.ReadAsync(ReadScope.Full, Ct));
        Assert.Equal(new Version(2026, 12, 1, 0), _host.Current!.Value.Info.Version);
        Assert.Equal(1, _readers.Running);
    }

    [Fact]
    public async Task Without_a_program_reading_fails_and_the_info_is_null()
    {
        await Assert.ThrowsAsync<IOException>(() => _host.ReadAsync(ReadScope.Full, Ct));
        Assert.Null(await _host.GetInfoAsync(Ct));
        Assert.Null(_host.Current);
    }

    [Fact]
    public async Task A_failed_program_is_started_again_after_a_growing_pause()
    {
        _readers.AddBundled("2026.12.1.0");
        _readers.Reply = command => command == "info" ? null : """{"error":"a driver failed"}""";

        var failure = await Assert.ThrowsAsync<IOException>(() => _host.ReadAsync(ReadScope.Full, Ct));
        Assert.Contains("a driver failed", failure.Message, StringComparison.Ordinal);
        Assert.Equal(0, _readers.Running);
        Assert.Null(await _host.ReadAsync(ReadScope.Full, Ct));
        _time.Advance(TimeSpan.FromSeconds(10));
        await Assert.ThrowsAsync<IOException>(() => _host.ReadAsync(ReadScope.Full, Ct));
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Null(await _host.ReadAsync(ReadScope.Full, Ct));
        _time.Advance(TimeSpan.FromSeconds(10));
        _readers.Reply = _ => null;

        Assert.Single((await _host.ReadAsync(ReadScope.Quick, Ct))!);
        Assert.Equal("rescan", _readers.Commands.Last());
        Assert.Equal(3, _readers.Started.Count);
    }

    [Fact]
    public async Task A_program_that_keeps_failing_makes_room_for_the_older_one()
    {
        _readers.AddBundled("2026.12.1.0");
        string newer = _readers.AddDownload("2026.12.15.2152");
        _readers.FailingReads.Add(FakeDeviceReaders.FileName("2026.12.15.2152"));

        for (int i = 0; i < 3; i++)
        {
            await Assert.ThrowsAsync<IOException>(() => _host.ReadAsync(ReadScope.Full, Ct));
            _time.Advance(TimeSpan.FromMinutes(1));
        }

        Assert.Single((await _host.ReadAsync(ReadScope.Full, Ct))!);
        Assert.Equal(new Version(2026, 12, 1, 0), _host.Current!.Value.Info.Version);
        Assert.True(File.Exists(newer)); // it gets another chance at the next start of the app
    }

    [Fact]
    public async Task A_replaced_program_stays_until_the_new_one_has_read()
    {
        string old = _readers.AddDownload("2026.12.1.0");
        _readers.AddDownload("2026.12.15.2152");

        await _host.GetInfoAsync(Ct);
        Assert.True(File.Exists(old));
        await _host.ReadAsync(ReadScope.Full, Ct);
        Assert.False(File.Exists(old));
    }

    [Fact]
    public async Task A_program_that_hangs_is_ended()
    {
        _readers.AddBundled("2026.12.1.0");
        _readers.Reply = command => command == "info" ? null : "hang";

        var read = _host.ReadAsync(ReadScope.Full, Ct);
        Assert.False(read.IsCompleted);
        _time.Advance(TimeSpan.FromSeconds(60));

        await Assert.ThrowsAsync<TimeoutException>(() => read);
        Assert.Equal(0, _readers.Running);
    }

    [Fact]
    public async Task Switches_to_a_newer_program_and_deletes_the_one_it_replaced()
    {
        _readers.AddBundled("2026.12.1.0");
        string old = _readers.AddDownload("2026.12.15.2152");
        await _host.ReadAsync(ReadScope.Full, Ct);
        int changes = 0;
        _host.CurrentChanged += (_, _) => changes++;
        _readers.AddDownload("2026.12.20.800");

        var info = await _host.SwitchToNewestAsync(Ct);

        Assert.Equal(new Version(2026, 12, 20, 800), info!.Version);
        Assert.Equal(1, changes);
        Assert.Equal(1, _readers.Running);
        await _host.ReadAsync(ReadScope.Quick, Ct);
        Assert.Equal("rescan", _readers.Commands.Last());
        Assert.False(File.Exists(old));
    }

    [Fact]
    public async Task Dispose_ends_the_program_in_the_middle_of_a_read()
    {
        _readers.AddBundled("2026.12.1.0");
        _readers.Reply = command => command == "info" ? null : "hang";
        var read = _host.ReadAsync(ReadScope.Full, Ct);

        _host.Dispose();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read);
        Assert.Equal(0, _readers.Running);
    }
}

/// <summary>
/// The real helper program, when native/build.ps1 has built it (the Build workflow does before the tests): what it
/// writes is what the app reads.
/// </summary>
public class DeviceReaderProgramTests
{
    [Fact]
    public async Task The_built_program_answers_every_command()
    {
        string built = Path.Combine(AppContext.BaseDirectory, "../../../../native/out/win-x64");
        Assert.SkipUnless(OperatingSystem.IsWindows() && Directory.Exists(built), "native/build.ps1 has not been run");
        var programs = new DevicePrograms(built, Path.Combine(built, "none"));
        using var host = new DeviceReaderHost(programs);
        var token = TestContext.Current.CancellationToken;

        var info = await host.GetInfoAsync(token);

        Assert.Equal(Assert.Single(programs.Find()).Version, info?.Version);
        Assert.InRange(info!.ChangedAt.Year, 2026, 2100);
        Assert.True(info.Families.Count > 100);
        foreach (var scope in Enum.GetValues<ReadScope>())
            Assert.All((await host.ReadAsync(scope, token))!, d => Assert.NotEmpty(d.Key)); // a runner has no devices
    }
}
