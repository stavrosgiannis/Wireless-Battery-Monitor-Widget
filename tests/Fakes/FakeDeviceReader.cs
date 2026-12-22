using System.Collections.Concurrent;
using System.Text.Json;
using Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;

namespace Wireless_Battery_Monitor_Widget.Tests.Fakes;

/// <summary>
/// The helper programs of a test: empty files with the right names, and a fake process for each that answers "info"
/// with the version in its name and every read with <see cref="Devices"/>.
/// </summary>
internal sealed class FakeDeviceReaders(string root)
{
    public DevicePrograms Programs { get; } = new(Path.Combine(root, "bundled"), Path.Combine(root, "downloads"));

    /// <summary>The JSON of the devices every read reports.</summary>
    public string Devices { get; set; } = "";

    /// <summary>Overrides the reply to a command; may throw. Null: the normal reply.</summary>
    public Func<string, string?> Reply { get; set; } = _ => null;

    /// <summary>File names that start but never answer anything sensible.</summary>
    public HashSet<string> Broken { get; } = [];

    /// <summary>File names that answer "info" but fail every read.</summary>
    public HashSet<string> FailingReads { get; } = [];

    /// <summary>Every command but "info", in order.</summary>
    public ConcurrentQueue<string> Commands { get; } = new();

    public List<string> Started { get; } = [];

    public int Running;

    public string AddBundled(string version) => Add(Path.Combine(root, "bundled"), version);

    public string AddDownload(string version) => Add(Programs.DownloadDir, version);

    public IDeviceReaderProcess Start(string path)
    {
        Started.Add(Path.GetFileName(path));
        Interlocked.Increment(ref Running);
        return new FakeProcess(this, path);
    }

    public static string FileName(string version) => $"WirelessBatteryMonitor.Devices-p{DevicePrograms.Protocol}-{version}.exe";

    private static string Add(string dir, string version)
    {
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, FileName(version));
        File.WriteAllText(path, "");
        return path;
    }

    private sealed class FakeProcess(FakeDeviceReaders readers, string path) : IDeviceReaderProcess
    {
        private bool _disposed;

        public async Task<string> AskAsync(string command, CancellationToken token)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            string name = Path.GetFileName(path);
            if (readers.Broken.Contains(name)) return "Bad image";
            if (command != "info") readers.Commands.Enqueue(command);
            if (command != "info" && readers.FailingReads.Contains(name)) return """{"error":"a driver failed"}""";
            if (readers.Reply(command) is { } reply)
            {
                if (reply == "hang") await Task.Delay(Timeout.Infinite, token);
                return reply;
            }
            if (command != "info") return $$"""{"devices":[{{readers.Devices}}]}""";
            string version = Path.GetFileNameWithoutExtension(name).Split('-')[^1];
            return JsonSerializer.Serialize(new
            {
                protocol = DevicePrograms.Protocol,
                version,
                commit = "abc",
                families = new[] { new { name = "Logitech", notes = "HID++" } },
            });
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Interlocked.Decrement(ref readers.Running);
        }
    }
}

/// <summary>Device changes the test raises.</summary>
internal sealed class FakeDeviceChanges : IDeviceChanges
{
    private Action<string>? _onChange;

    public bool IsWatched => _onChange is not null;

    public void Raise(string path) => _onChange?.Invoke(path);

    public IDisposable Watch(Action<string> onChange)
    {
        _onChange = onChange;
        return new Stop(this);
    }

    private sealed class Stop(FakeDeviceChanges changes) : IDisposable
    {
        public void Dispose() => changes._onChange = null;
    }
}
