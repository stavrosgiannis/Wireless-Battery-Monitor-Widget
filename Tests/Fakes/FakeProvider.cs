using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;

namespace Wireless_Battery_Monitor_Widget.Tests.Fakes;

/// <summary>A provider whose device list the test sets.</summary>
internal sealed class FakeProvider(string id = "fake") : IBatteryProvider
{
    public ProviderInfo Info { get; } = new(id, id, ProviderCapabilities.None);

    public event EventHandler<IReadOnlyList<WirelessDevice>>? DevicesChanged;

    public IReadOnlyList<WirelessDevice> Devices { get; private set; } = [];

    public int StartCount { get; private set; }

    public int RefreshCount { get; private set; }

    public void Set(params WirelessDevice[] devices)
    {
        Devices = devices;
        DevicesChanged?.Invoke(this, devices);
    }

    public void Start() => StartCount++;

    public Task RefreshNowAsync()
    {
        RefreshCount++;
        return Task.CompletedTask;
    }

    public void Dispose() { }
}
