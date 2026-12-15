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
            var merged = Merge(_providers.SelectMany((p, index) => p.Devices.Select(d => (index, d))));
            LastUpdated = DateTime.Now;
            // A change hidden by the merge (e.g. a duplicate) would only make the UI rebuild for nothing.
            if (merged.SequenceEqual(_devices)) return;
            _devices = merged;
            DevicesChanged?.Invoke(this, _devices);
        }
    }

    /// <summary>
    /// Drops duplicates and sorts mouse, keyboard, headset, … then by name. A duplicate is the same id from two
    /// providers (the first provider wins), or one physical device that two providers see under different ids,
    /// e.g. a headset paired over Bluetooth that is also on its 2.4 GHz base station. Those are recognized by
    /// kind and name; the reading that tells more (a level, then a charging state) stays, ties go to the first
    /// provider. Devices of one provider are never merged with each other (two identical headsets stay two).
    /// </summary>
    /// <param name="devices">Every device with the index of the provider that reported it.</param>
    internal static List<WirelessDevice> Merge(IEnumerable<(int Provider, WirelessDevice Device)> devices)
    {
        var unique = devices.DistinctBy(t => t.Device.Id, StringComparer.OrdinalIgnoreCase).ToList();
        var dropped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in unique.Where(t => SameDeviceKey(t.Device) is not null).GroupBy(t => SameDeviceKey(t.Device)))
        {
            if (group.Select(t => t.Provider).Distinct().Count() < 2) continue;
            int keep = group.OrderByDescending(t => Information(t.Device)).ThenBy(t => t.Provider).First().Provider;
            foreach (var (provider, device) in group)
                if (provider != keep) dropped.Add(device.Id);
        }

        return unique
            .Select(t => t.Device)
            .Where(d => !dropped.Contains(d.Id))
            .OrderBy(d => d.Kind == DeviceKind.Unknown ? int.MaxValue : (int)d.Kind)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Kind plus the name's letters and digits ("Arctis Nova Pro Wireless" → "arctisnovaprowireless"); null: never merged.</summary>
    private static (DeviceKind, string)? SameDeviceKey(WirelessDevice device)
    {
        if (device.Kind == DeviceKind.Unknown) return null;
        string name = string.Concat(device.Name.Where(char.IsLetterOrDigit)).ToLowerInvariant();
        return name.Length == 0 ? null : (device.Kind, name);
    }

    private static int Information(WirelessDevice device) =>
        device.Battery is null ? 0 : device.Battery.IsCharging is null ? 1 : 2;

    /// <summary>Unsubscribes only; the providers belong to the DI container, which disposes them.</summary>
    public void Dispose()
    {
        foreach (var provider in _providers) provider.DevicesChanged -= OnProviderChanged;
    }
}
