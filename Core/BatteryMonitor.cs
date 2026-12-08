using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;

namespace Wireless_Battery_Monitor_Widget.Core;

/// <summary>
/// Combines all registered battery providers into one device list, sorted by device kind, then name.
/// This is the only thing the UI talks to; it knows no provider by name.
/// </summary>
public sealed class BatteryMonitor : IDisposable
{
    private readonly IReadOnlyList<IBatteryProvider> _providers;
    private readonly Lock _gate = new();
    private IReadOnlyList<WirelessDevice> _devices = [];

    public BatteryMonitor(IEnumerable<IBatteryProvider> providers)
    {
        _providers = providers.ToList();
        foreach (var provider in _providers) provider.DevicesChanged += OnProviderChanged;
    }

    /// <summary>Raised (on a background thread) with the merged list whenever any provider changes.</summary>
    public event EventHandler<IReadOnlyList<WirelessDevice>>? DevicesChanged;

    public IReadOnlyList<WirelessDevice> Devices => _devices;

    /// <summary>The registered providers, e.g. for a later settings page.</summary>
    public IReadOnlyList<ProviderInfo> Providers => _providers.Select(p => p.Info).ToList();

    /// <summary>When the device list last changed or a manual refresh finished; null before the first result.</summary>
    public DateTime? LastUpdated { get; private set; }

    public void Start()
    {
        foreach (var provider in _providers) provider.Start();
    }

    public async Task RefreshNowAsync()
    {
        await Task.WhenAll(_providers.Select(p => p.RefreshNowAsync())).ConfigureAwait(false);
        LastUpdated = DateTime.Now;
    }

    private void OnProviderChanged(object? sender, IReadOnlyList<WirelessDevice> _)
    {
        // Raised inside the lock so subscribers never get an older snapshot after a newer one.
        // Subscribers only enqueue work on their dispatcher, so this cannot deadlock.
        lock (_gate)
        {
            var merged = Merge(_providers.SelectMany(p => p.Devices));
            LastUpdated = DateTime.Now;
            // A change hidden by the merge (e.g. a duplicate) would only make the UI rebuild for nothing.
            if (merged.SequenceEqual(_devices)) return;
            _devices = merged;
            DevicesChanged?.Invoke(this, _devices);
        }
    }

    /// <summary>Drops duplicates (same id from two providers, first one wins) and sorts mouse, keyboard, headset, …</summary>
    private static List<WirelessDevice> Merge(IEnumerable<WirelessDevice> devices) => devices
        .DistinctBy(d => d.Id, StringComparer.OrdinalIgnoreCase)
        .OrderBy(d => d.Kind == DeviceKind.Unknown ? int.MaxValue : (int)d.Kind)
        .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    /// <summary>Unsubscribes only; the providers belong to the DI container, which disposes them.</summary>
    public void Dispose()
    {
        foreach (var provider in _providers) provider.DevicesChanged -= OnProviderChanged;
    }
}
