using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;

namespace Wireless_Battery_Monitor_Widget.Providers.BatteryHub;

/// <summary>
/// Reads every device through the helper program (native/device-reader), which holds the drivers of the BatteryHub
/// project. This class only decides when to ask it for what: everything once a minute and after a USB or Bluetooth
/// change, and in between only the devices whose state changes soon. Which devices exist, how they are read and
/// how long a silent one stays is the helper's business.
/// </summary>
internal sealed class BatteryHubReader(DeviceReaderHost host, IDeviceChanges changes, TimeProvider time) : IWatchingBatteryReader
{
    /// <summary>A device just plugged in needs a moment before it answers, and it brings several interfaces.</summary>
    internal static readonly TimeSpan ChangeDelay = TimeSpan.FromSeconds(1);

    internal static readonly TimeSpan FullReadInterval = TimeSpan.FromSeconds(60);

    private readonly Lock _gate = new();
    private IDisposable? _watch;
    private IReadOnlyList<WirelessDevice>? _last;
    private long _fullReadAt;
    private bool _rescan;
    private volatile bool _isReading;

    public ProviderInfo Info { get; } = new("batteryhub", "BatteryHub");

    public TimeSpan SafetyPollInterval { get; } = TimeSpan.FromSeconds(10);

    public event EventHandler<ReaderEvent>? Changed;

    public void StartWatching()
    {
        _watch ??= changes.Watch(OnDeviceChange);
        host.CurrentChanged += OnProgramChanged;
    }

    public void StopWatching()
    {
        host.CurrentChanged -= OnProgramChanged;
        _watch?.Dispose();
        _watch = null;
    }

    public void RescanOnNextRead()
    {
        lock (_gate) _rescan = true;
    }

    public async Task<IReadOnlyList<WirelessDevice>> ReadAllAsync(CancellationToken token)
    {
        var scope = NextScope();
        _isReading = true;
        try
        {
            if (await host.ReadAsync(scope, token).ConfigureAwait(false) is not { } read) return _last ?? [];
            if (scope != ReadScope.Quick) _fullReadAt = time.GetTimestamp();
            return _last = [.. read.Select(ToDevice)];
        }
        finally
        {
            _isReading = false;
        }
    }

    private ReadScope NextScope()
    {
        lock (_gate)
        {
            bool rescan = _rescan;
            _rescan = false;
            if (rescan || _last is null) return ReadScope.Rescan;
        }
        return time.GetElapsedTime(_fullReadAt) >= FullReadInterval ? ReadScope.Full : ReadScope.Quick;
    }

    private void OnDeviceChange(string path)
    {
        bool isBluetooth = path.Contains("BTH", StringComparison.OrdinalIgnoreCase);
        if (!isBluetooth && !path.StartsWith(@"\\?\HID#", StringComparison.OrdinalIgnoreCase)) return;
        // Reading a Bluetooth device can itself connect it and bring up its interfaces: no read after that read.
        if (isBluetooth && _isReading) return;
        RescanOnNextRead();
        Changed?.Invoke(this, new ReaderEvent.RefreshRequested("device change", ChangeDelay));
    }

    /// <summary>A program just fetched may know more devices.</summary>
    private void OnProgramChanged(object? sender, EventArgs e)
    {
        if (_last is null) return; // the first read is on its way
        Changed?.Invoke(this, new ReaderEvent.RefreshRequested("new device state", TimeSpan.Zero));
    }

    private static WirelessDevice ToDevice(ReaderDevice device)
    {
        var connection = device.Connection switch
        {
            "bluetooth" => ConnectionType.Bluetooth,
            "station" => ConnectionType.BaseStation,
            "cable" => ConnectionType.UsbCable,
            _ => ConnectionType.UsbReceiver,
        };
        // Windows' Bluetooth level comes without a charging state; what looks like "not charging" is "not known".
        bool? isCharging = device.Charging ? true : connection == ConnectionType.Bluetooth ? null : false;
        return new WirelessDevice(
            device.Key,
            device.Name,
            device.Kind switch
            {
                "mouse" => DeviceKind.Mouse,
                "keyboard" => DeviceKind.Keyboard,
                "headphones" => DeviceKind.Headphones,
                "gamepad" => DeviceKind.Gamepad,
                "phone" => DeviceKind.Phone,
                _ => DeviceKind.Unknown,
            },
            connection,
            device.Percent is { } percent ? new BatteryState(percent, isCharging) : null)
        {
            ExtraBatteries = new([.. Extra(ExtraBatteryKind.ChargingSlot, device.Dock), .. Extra(ExtraBatteryKind.ChargingCase, device.Case)]),
        };
    }

    private static IEnumerable<ExtraBattery> Extra(ExtraBatteryKind kind, ReaderBattery? battery) =>
        battery is null ? [] : [new(kind, new BatteryState(battery.Percent, battery.Charging))];
}
