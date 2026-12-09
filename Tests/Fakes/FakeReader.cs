using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;

namespace Wireless_Battery_Monitor_Widget.Tests.Fakes;

/// <summary>A reader that returns <see cref="Result"/> (or throws <see cref="Failure"/>) and counts its reads.</summary>
internal class FakeReader : IBatteryReader
{
    private int _inFlight;

    public ProviderInfo Info { get; } = new("fake", "Fake", ProviderCapabilities.None);

    public IReadOnlyList<WirelessDevice> Result { get; set; } = [];

    public Exception? Failure { get; set; }

    /// <summary>When set, each read waits for one release of this semaphore.</summary>
    public SemaphoreSlim? Gate { get; set; }

    public int Reads;

    public int MaxConcurrentReads;

    /// <summary>Handed to the provider as found at the start of each read, before <see cref="Gate"/>.</summary>
    public IReadOnlyList<WirelessDevice> FoundEarly { get; set; } = [];

    public Task<IReadOnlyList<WirelessDevice>> ReadAllAsync(Action<WirelessDevice> found, CancellationToken token)
    {
        foreach (var device in FoundEarly) found(device);
        return ReadAllAsync(token);
    }

    public async Task<IReadOnlyList<WirelessDevice>> ReadAllAsync(CancellationToken token)
    {
        Interlocked.Increment(ref Reads);
        int now = Interlocked.Increment(ref _inFlight);
        MaxConcurrentReads = Math.Max(MaxConcurrentReads, now);
        try
        {
            if (Gate is not null) await Gate.WaitAsync(token);
            if (Failure is not null) throw Failure;
            return Result.ToList();
        }
        finally
        {
            Interlocked.Decrement(ref _inFlight);
        }
    }
}

/// <summary>A reader with events the test raises.</summary>
internal sealed class FakeWatchingReader(TimeSpan safetyPollInterval) : FakeReader, IWatchingBatteryReader
{
    public TimeSpan SafetyPollInterval { get; } = safetyPollInterval;

    public event EventHandler<ReaderEvent>? Changed;

    public bool FailToStart { get; set; }

    public int StartCount { get; private set; }

    public int StopCount { get; private set; }

    public void Raise(ReaderEvent e) => Changed?.Invoke(this, e);

    public bool HasSubscribers => Changed is not null;

    public void StartWatching()
    {
        StartCount++;
        if (FailToStart) throw new InvalidOperationException("no watcher");
    }

    public void StopWatching() => StopCount++;
}
