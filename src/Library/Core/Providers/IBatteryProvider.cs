using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.Core.Providers;

/// <summary>
/// A source of wireless devices and their battery levels (one technology or one vendor protocol).
/// Most HID vendors only need an <see cref="IBatteryReader"/>; <see cref="ReaderBatteryProvider"/> turns
/// that into a provider.
/// </summary>
public interface IBatteryProvider : IDisposable
{
    ProviderInfo Info { get; }

    /// <summary>Raised (on a background thread) whenever the device list or a battery value changes.</summary>
    event EventHandler<IReadOnlyList<WirelessDevice>>? DevicesChanged;

    /// <summary>Latest snapshot.</summary>
    IReadOnlyList<WirelessDevice> Devices { get; }

    void Start();

    /// <summary>Forces an immediate re-read of all battery values.</summary>
    Task RefreshNowAsync();
}

/// <summary>Reads all devices of one vendor protocol once; scheduling is done by the caller.</summary>
public interface IBatteryReader
{
    ProviderInfo Info { get; }

    /// <summary>Reads every present device. Must not throw for one unreachable device.</summary>
    Task<IReadOnlyList<WirelessDevice>> ReadAllAsync(CancellationToken token);

    /// <summary>
    /// Like <see cref="ReadAllAsync(CancellationToken)"/>, but also hands each device to
    /// <paramref name="found"/> as soon as it is read, so the first devices can be shown before slow ones
    /// (or ones that never answer) are done. <paramref name="found"/> may be called from several threads at
    /// once. The returned list stays the complete result; readers that can't report early just return it.
    /// </summary>
    Task<IReadOnlyList<WirelessDevice>> ReadAllAsync(Action<WirelessDevice> found, CancellationToken token) =>
        ReadAllAsync(token);
}

/// <summary>Identifies a provider, e.g. for logging and a later per-provider on/off setting.</summary>
/// <param name="Id">Stable, lower-case id ("bluetooth", "logitech", …).</param>
public sealed record ProviderInfo(string Id, string DisplayName);
