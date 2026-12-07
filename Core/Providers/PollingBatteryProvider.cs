using System.Diagnostics;
using Wireless_Battery_Monitor_Widget.Core.Devices;

namespace Wireless_Battery_Monitor_Widget.Core.Providers;

/// <summary>
/// Runs an <see cref="IBatteryReader"/> right after start and then at a fixed interval. One poll runs at a
/// time; a failing reader yields an unchanged device list instead of an exception.
/// </summary>
public sealed class PollingBatteryProvider : IBatteryProvider
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(60);

    private readonly IBatteryReader _reader;
    private readonly TimeSpan _interval;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();
    private Timer? _pollTimer;
    private IReadOnlyList<WirelessDevice> _devices = [];

    public PollingBatteryProvider(IBatteryReader reader, TimeSpan? interval = null)
    {
        _reader = reader;
        _interval = interval ?? DefaultInterval;
    }

    public ProviderInfo Info => _reader.Info;

    public event EventHandler<IReadOnlyList<WirelessDevice>>? DevicesChanged;

    public IReadOnlyList<WirelessDevice> Devices => _devices;

    public void Start()
    {
        _pollTimer ??= new Timer(_ => _ = RefreshNowAsync(), null, TimeSpan.Zero, _interval);
    }

    public async Task RefreshNowAsync()
    {
        if (_shutdown.IsCancellationRequested) return;
        await _refreshLock.WaitAsync().ConfigureAwait(false);
        try
        {
            var result = await _reader.ReadAllAsync(_shutdown.Token).ConfigureAwait(false);
            if (!result.SequenceEqual(_devices))
            {
                _devices = result;
                DevicesChanged?.Invoke(this, result);
            }
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
            // shutting down
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[{Info.Id}] Refresh failed: {ex}");
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    public void Dispose()
    {
        _pollTimer?.Dispose();
        _pollTimer = null;
        _shutdown.Cancel();
    }
}
