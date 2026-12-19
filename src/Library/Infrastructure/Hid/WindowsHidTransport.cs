namespace Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

/// <summary>
/// The real <see cref="IHidTransport"/>: <see cref="HidInterfaces"/>, <see cref="HidDevice"/>, <see cref="HidDeviceWatcher"/>,
/// <see cref="HidInputListener"/>.
/// </summary>
internal sealed class WindowsHidTransport : IHidTransport
{
    public static WindowsHidTransport Instance { get; } = new();

    private WindowsHidTransport() { }

    /// <summary>Synchronous: listing the collections takes well under a millisecond (<see cref="HidInterfaces"/>).</summary>
    public Task<IReadOnlyList<string>> FindAsync(HidDeviceFilter filter)
    {
        try
        {
            return Task.FromResult(HidInterfaces.Find(filter));
        }
        catch (InvalidOperationException ex)
        {
            return Task.FromException<IReadOnlyList<string>>(ex);
        }
    }

    public IHidConnection? TryOpen(string path, HidOpenMode mode = HidOpenMode.ReadWrite) => HidDevice.TryOpen(path, mode);

    public IDisposable WatchArrivals(IReadOnlyList<HidDeviceFilter> filters, Action<HidDeviceChange> onChange)
    {
        var watcher = new HidDeviceWatcher([.. filters]);
        watcher.Changed += (_, change) => onChange(change);
        watcher.Start();
        return watcher;
    }

    public IDisposable? Listen(string path, Action<byte[]> onReport, Action onEnded) =>
        HidInputListener.Start(path, onReport, _ => onEnded());
}
