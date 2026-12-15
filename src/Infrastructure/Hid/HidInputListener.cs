using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

/// <summary>
/// Keeps one HID collection open and hands every input report to a callback, for devices that push
/// notifications. Uses its own handle: Windows gives each open handle a copy of every input report, so
/// request/response traffic on other handles is neither disturbed nor stolen (the callback sees those
/// replies too and has to ignore them). The pending read is overlapped I/O: no thread, no CPU while idle.
/// The listener ends by itself when the device goes away.
/// </summary>
internal sealed class HidInputListener : IDisposable
{
    private readonly HidDevice _device;
    private readonly Action<byte[]> _onReport;
    private readonly Action<HidInputListener>? _onEnded;
    private readonly CancellationTokenSource _stop = new();

    private HidInputListener(HidDevice device, Action<byte[]> onReport, Action<HidInputListener>? onEnded)
    {
        _device = device;
        _onReport = onReport;
        _onEnded = onEnded;
    }

    public string Path => _device.Path;

    /// <summary>Opens <paramref name="path"/> and starts listening; null if it cannot be opened.</summary>
    /// <param name="onReport">Called for each input report on a thread-pool thread, one at a time.</param>
    /// <param name="onEnded">Called once when the device was removed or failed (not after <see cref="Dispose"/>).</param>
    public static HidInputListener? Start(string path, Action<byte[]> onReport, Action<HidInputListener>? onEnded = null)
    {
        var device = HidDevice.TryOpen(path);
        if (device is null) return null;
        var listener = new HidInputListener(device, onReport, onEnded);
        _ = listener.RunAsync();
        return listener;
    }

    private async Task RunAsync()
    {
        await Task.Yield(); // let Start return (and the caller register us) before onEnded can run
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var report = await _device.ReadAsync(_stop.Token).ConfigureAwait(false);
                try
                {
                    _onReport(report);
                }
                catch (Exception ex)
                {
                    AppLog.Error("HidListener", $"Handler failed: {ex}");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException)
        {
            if (_stop.IsCancellationRequested) return; // disposed
            AppLog.Warn("HidListener", $"{Path}: {ex.Message}");
        }
        catch (Exception ex)
        {
            // Anything else (e.g. a Win32Exception from the overlapped read) must end the listener the normal
            // way too: this task is discarded, so a fault would go unseen, onEnded would never run, and the
            // owner would keep the dead listener registered and never reopen the device.
            if (_stop.IsCancellationRequested) return; // disposed
            AppLog.Error("HidListener", $"{Path}: read failed: {ex}");
        }

        if (_stop.IsCancellationRequested) return;
        _device.Dispose();
        try
        {
            _onEnded?.Invoke(this);
        }
        catch (Exception ex)
        {
            AppLog.Error("HidListener", $"End handler failed: {ex}");
        }
    }

    public void Dispose()
    {
        if (_stop.IsCancellationRequested) return;
        _stop.Cancel();
        _device.Dispose();
    }
}
