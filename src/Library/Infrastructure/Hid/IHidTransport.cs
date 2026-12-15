namespace Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

/// <summary>A matching HID collection appeared (device plugged in, receiver paired) or went away.</summary>
internal sealed record HidDeviceChange(string Path, bool Arrived);

/// <summary>
/// Everything a HID reader needs from Windows: finding, opening, watching and listening to HID collections.
/// <see cref="WindowsHidTransport"/> is the real one; tests pass a fake, so readers run without hardware.
/// </summary>
internal interface IHidTransport
{
    /// <summary>Interface paths of all present collections that match <paramref name="filter"/>.</summary>
    Task<IReadOnlyList<string>> FindAsync(HidDeviceFilter filter);

    /// <summary>Opens a collection for request / response; null if it can't be opened.</summary>
    IHidConnection? TryOpen(string path, HidOpenMode mode = HidOpenMode.ReadWrite);

    /// <summary>Reports collections matching any filter as they arrive or leave (not the ones present at start).</summary>
    /// <returns>Disposing stops watching.</returns>
    IDisposable WatchArrivals(IReadOnlyList<HidDeviceFilter> filters, Action<HidDeviceChange> onChange);

    /// <summary>Opens its own handle on <paramref name="path"/> and hands every input report to <paramref name="onReport"/>.</summary>
    /// <param name="onEnded">Called once when the device went away or failed (not after disposing).</param>
    /// <returns>The listener (disposing stops it), or null if the collection can't be opened.</returns>
    IDisposable? Listen(string path, Action<byte[]> onReport, Action onEnded);
}

/// <summary>How a collection is opened.</summary>
internal enum HidOpenMode
{
    /// <summary>Output and input reports (vendor-defined collections).</summary>
    ReadWrite,
    /// <summary>No read / write access, only feature reports; works for mouse and keyboard collections too.</summary>
    FeaturesOnly,
}

/// <summary>An open HID collection: output reports out, input reports in, feature reports both ways.</summary>
internal interface IHidConnection : IDisposable
{
    string Path { get; }

    /// <summary>Writes one output report; <paramref name="report"/> starts with the report id and is zero-padded.</summary>
    Task WriteAsync(ReadOnlyMemory<byte> report, CancellationToken token);

    /// <summary>Reads the next input report (including the report id byte).</summary>
    Task<byte[]> ReadAsync(CancellationToken token);

    /// <summary>Sends one feature report; <paramref name="report"/> starts with the report id and is zero-padded.</summary>
    Task SetFeatureAsync(ReadOnlyMemory<byte> report, CancellationToken token);

    /// <summary>Gets one feature report (including the report id byte).</summary>
    Task<byte[]> GetFeatureAsync(byte reportId, CancellationToken token);

    /// <summary>Asks the device for its current input report with this id (HidD_GetInputReport), instead of waiting for one.</summary>
    Task<byte[]> GetInputReportAsync(byte reportId, CancellationToken token);
}
