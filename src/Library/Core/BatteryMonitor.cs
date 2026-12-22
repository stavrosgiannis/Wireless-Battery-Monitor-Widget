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

    /// <summary>
    /// Drops duplicates and sorts mouse, keyboard, headset, … then by name. A duplicate is the same id twice, or one
    /// physical device seen over Bluetooth and over its receiver (or cable), e.g. a headset paired with the PC that
    /// is also on its 2.4 GHz base station. Those are recognized by kind and name; the reading that tells more (a
    /// level, then a charging state) stays, on a tie the receiver's. Two devices of the same connection are never
    /// merged (two identical headsets stay two).
    /// </summary>
    internal static List<WirelessDevice> Merge(IEnumerable<WirelessDevice> devices)
    {
        var unique = devices.DistinctBy(d => d.Id, StringComparer.OrdinalIgnoreCase).ToList();
        var dropped = new HashSet<WirelessDevice>(ReferenceEqualityComparer.Instance);
        foreach (var bluetooth in unique.Where(d => d.Connection == ConnectionType.Bluetooth))
        {
            var same = unique.Where(d => d.Connection != ConnectionType.Bluetooth && IsSameDevice(bluetooth, d)).ToList();
            if (same.Count == 0) continue;
            if (same.Max(Information) >= Information(bluetooth)) dropped.Add(bluetooth);
            else dropped.UnionWith(same);
        }

        return unique
            .Where(d => !dropped.Contains(d))
            .OrderBy(d => d.Kind == DeviceKind.Unknown ? int.MaxValue : (int)d.Kind)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// The same kind and name (letters and digits only), where one name may have the brand in front: the "SteelSeries
    /// Arctis Nova Pro Wireless" on its base station is "Arctis Nova Pro Wireless" over Bluetooth.
    /// </summary>
    private static bool IsSameDevice(WirelessDevice a, WirelessDevice b)
    {
        if (a.Kind != b.Kind || a.Kind == DeviceKind.Unknown) return false;
        string nameA = Letters(a.Name), nameB = Letters(b.Name);
        return nameA.Length > 0 && nameB.Length > 0
            && (nameA == nameB || nameA == Letters(WithoutFirstWord(b.Name)) || nameB == Letters(WithoutFirstWord(a.Name)));

        static string Letters(string name) => string.Concat(name.Where(char.IsLetterOrDigit)).ToLowerInvariant();
        static string WithoutFirstWord(string name) => name[(name.IndexOf(' ', StringComparison.Ordinal) + 1)..];
    }

    private static int Information(WirelessDevice device) =>
        device.Battery is null ? 0 : device.Battery.IsCharging is null ? 1 : 2;

    /// <summary>Unsubscribes only; the providers belong to the DI container, which disposes them.</summary>
    public void Dispose()
    {
        foreach (var provider in _providers) provider.DevicesChanged -= OnProviderChanged;
    }
}
