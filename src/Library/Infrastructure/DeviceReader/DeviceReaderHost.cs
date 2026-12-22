using System.Text.Json;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;

/// <summary>What a read asks; see native/device-reader/src/main.rs.</summary>
internal enum ReadScope
{
    /// <summary>Only the devices whose state changes soon (headsets, devices that are off or asleep).</summary>
    Quick,
    /// <summary>Every device.</summary>
    Full,
    /// <summary>Every device, and looks for paired ones again.</summary>
    Rescan,
}

/// <summary>
/// Keeps one helper program running and talks to it, one command at a time. It starts the newest of
/// <see cref="DevicePrograms"/> with the first command, checks what it says about itself, and falls back to the next
/// one when it does not answer. A program that ends or hangs is started again with a later command, after a pause
/// that grows while it keeps failing; after a few failures in a row the next older one gets its turn, because a
/// fetched one is made from BatteryHub's newest code and nobody has tried it before.
/// </summary>
public sealed class DeviceReaderHost : IDisposable
{
    private static readonly TimeSpan InfoTimeout = TimeSpan.FromSeconds(15); // a virus scanner may look at it first
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan FirstPause = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(10);
    private const int FailuresBeforeOlder = 3;

    private readonly DevicePrograms _programs;
    private readonly Func<string, IDeviceReaderProcess> _start;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();

    private IDeviceReaderProcess? _process;
    private readonly HashSet<DeviceProgram> _unfit = []; // failed too often; only used when there is no other
    private bool _isFresh;
    private int _failures;
    private long _failedAt;

    public DeviceReaderHost(DevicePrograms programs) : this(programs, DeviceReaderProcess.Start, TimeProvider.System)
    {
    }

    /// <param name="start">Starts the program at a path (tests pass a fake).</param>
    internal DeviceReaderHost(DevicePrograms programs, Func<string, IDeviceReaderProcess> start, TimeProvider time)
    {
        _programs = programs;
        _start = start;
        _time = time;
    }

    /// <summary>The program in use and what it said about itself; null before the first command.</summary>
    public (DeviceProgram Program, DeviceReaderInfo Info)? Current { get; private set; }

    /// <summary>Raised on a background thread when another program is in use.</summary>
    public event EventHandler? CurrentChanged;

    /// <summary>
    /// Every device to show; null while the pause after a failure lasts. A program just started has read nothing
    /// yet, so its first read is always a <see cref="ReadScope.Rescan"/>.
    /// </summary>
    /// <exception cref="IOException">The program could not be started, ended, or reports an error.</exception>
    /// <exception cref="TimeoutException">It did not answer in time.</exception>
    internal async Task<IReadOnlyList<ReaderDevice>?> ReadAsync(ReadScope scope, CancellationToken token)
    {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (_failures > 0 && _time.GetElapsedTime(_failedAt) < Pause(_failures)) return null;
            try
            {
                var process = await RunningAsync(token).ConfigureAwait(false);
                string command = _isFresh ? "rescan" : scope switch { ReadScope.Quick => "quick", ReadScope.Full => "read", _ => "rescan" };
                string line = await AskAsync(process, command, ReadTimeout, token).ConfigureAwait(false);
                var reply = Parse(line, ReaderJson.Default.ReaderReply);
                var devices = reply?.Devices ?? throw new IOException($"The device reader reports: {reply?.Error ?? "something unexpected"}");
                if (_isFresh) _programs.DeleteDownloadsReplacedBy(Current!.Value.Program); // not before: it may have to come back
                _isFresh = false;
                _failures = 0;
                return devices;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException)
            {
                Stop();
                _failures++;
                _failedAt = _time.GetTimestamp();
                if (_failures >= FailuresBeforeOlder && Current is { } current && _unfit.Add(current.Program) && _programs.Find().Any(p => !_unfit.Contains(p)))
                {
                    AppLog.Error("Devices", $"{Path.GetFileName(current.Program.Path)} failed {_failures} times; the next older one takes over");
                    _failures = 0;
                }
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>What the program in use says about itself, starting one if none has run yet; null when that fails.</summary>
    public async Task<DeviceReaderInfo?> GetInfoAsync(CancellationToken token = default) =>
        Current?.Info ?? await StartAsync(restart: false, token).ConfigureAwait(false);

    /// <summary>Ends the running program, after the command it works on, and starts the newest one there is now.</summary>
    /// <returns>What that program says about itself; null when none could be started.</returns>
    public Task<DeviceReaderInfo?> SwitchToNewestAsync(CancellationToken token = default) => StartAsync(restart: true, token);

    private async Task<DeviceReaderInfo?> StartAsync(bool restart, CancellationToken token)
    {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (restart)
            {
                Stop();
                _unfit.Clear();
            }
            await RunningAsync(token).ConfigureAwait(false);
            _failures = 0;
            return Current?.Info;
        }
        catch (IOException)
        {
            return null; // logged where it happened
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The running program, or the newest that starts and answers. Call under the gate.</summary>
    private async Task<IDeviceReaderProcess> RunningAsync(CancellationToken token)
    {
        if (_process is not null) return _process;
        ObjectDisposedException.ThrowIf(_shutdown.IsCancellationRequested, this);
        foreach (var program in _programs.Find().OrderBy(_unfit.Contains)) // stable: newest first within each
        {
            IDeviceReaderProcess? process = null;
            try
            {
                process = _start(program.Path);
                string line = await AskAsync(process, "info", InfoTimeout, token).ConfigureAwait(false);
                if (Parse(line, ReaderJson.Default.DeviceReaderInfo) is not { Protocol: DevicePrograms.Protocol } info || info.Version != program.Version)
                    throw new IOException("It is not the program its name says.");
                bool changed = Current?.Program != program;
                Current = (program, info);
                _process = process;
                _isFresh = true;
                if (changed)
                {
                    AppLog.Info("Devices", $"device state {info.Version} (BatteryHub {info.Commit})");
                    CurrentChanged?.Invoke(this, EventArgs.Empty);
                }
                return process;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException)
            {
                process?.Dispose();
                AppLog.Error("Devices", $"{Path.GetFileName(program.Path)}: {ex.Message}");
            }
            catch
            {
                process?.Dispose();
                throw;
            }
        }
        throw new IOException("No device reader could be started.");
    }

    /// <summary>One command and its reply. A reply that was not waited for would answer the next command, so the program ends then.</summary>
    private async Task<string> AskAsync(IDeviceReaderProcess process, string command, TimeSpan timeout, CancellationToken token)
    {
        using var timer = new CancellationTokenSource(timeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, timer.Token, _shutdown.Token);
        try
        {
            return await process.AskAsync(command, linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Stop();
            if (timer.IsCancellationRequested) throw new TimeoutException($"No answer to \"{command}\" within {timeout.TotalSeconds:0} s.");
            throw;
        }
    }

    private static T? Parse<T>(string line, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize(line, type);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static TimeSpan Pause(int failures) =>
        TimeSpan.FromTicks(Math.Min(LongestPause.Ticks, FirstPause.Ticks << Math.Min(failures - 1, 10)));

    private void Stop()
    {
        _process?.Dispose();
        _process = null;
    }

    /// <summary>Ends the program, also in the middle of a read.</summary>
    public void Dispose()
    {
        if (_shutdown.IsCancellationRequested) return;
        _shutdown.Cancel();
        // The command that runs gives up now; the process must be gone when the app's files are replaced.
        bool entered = _gate.Wait(TimeSpan.FromSeconds(2));
        Stop();
        if (entered) _gate.Release();
    }
}
