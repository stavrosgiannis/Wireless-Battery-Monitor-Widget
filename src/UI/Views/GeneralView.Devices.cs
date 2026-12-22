using Microsoft.UI.Xaml;
using Wireless_Battery_Monitor_Widget.Services.Devices;

namespace Wireless_Battery_Monitor_Widget.UI.Views;

/// <summary>Panel "Kompatibilität", first row: which device state is in use, and "Geräte aktualisieren".</summary>
public sealed partial class GeneralView
{
    private void RefreshDevices()
    {
        if (_services is null) return;
        DevicesUpdateButton.IsEnabled = !_services.DeviceUpdates.IsRunning;
        DevicesStateText.Text = DevicesState(_services);
    }

    private static string DevicesState(GeneralViewServices services)
    {
        if (services.DeviceUpdates.IsRunning) return Strings.Get("DevicesUpdateRunning");
        if (services.DeviceUpdates.LastStatus is DeviceUpdateStatus.Failed) return Strings.Get("DevicesUpdateFailed");
        if (services.DeviceUpdates.LastStatus is DeviceUpdateStatus.NeedsNewerApp) return Strings.Get("DevicesUpdateNeedsApp");
        if (services.DeviceReader.Current is not { } current) return Strings.Get("DevicesStateUnknown");
        string key = services.DeviceUpdates.LastStatus switch
        {
            DeviceUpdateStatus.Updated => "DevicesUpdateDone",
            DeviceUpdateStatus.UpToDate => "DevicesUpdateNone",
            _ => "DevicesState",
        };
        return Strings.Format(key, current.Info.ChangedAt.ToLocalTime(), current.Info.Families.Count);
    }

    private void DevicesUpdateButton_Click(object sender, RoutedEventArgs e) =>
        _ = _services?.DeviceUpdates.UpdateAsync(); // never throws; the state changes refresh the row
}
