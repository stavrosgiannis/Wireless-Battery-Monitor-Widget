using Microsoft.UI.Xaml;
using Wireless_Battery_Monitor_Widget.Services.Updates;

namespace Wireless_Battery_Monitor_Widget.UI.Views;

/// <summary>
/// Panel "System", update check: the switch (in the toggle table), when GitHub was last asked, "Jetzt
/// prüfen", and a hint with a link to the release page while a newer version exists.
/// </summary>
public sealed partial class GeneralView
{
    private UpdateService Updates => _services!.Updates;

    private void RefreshUpdates()
    {
        if (_services is null) return;
        var updates = Updates;

        UpdateCheckNowButton.IsEnabled = updates.CanCheck && !updates.IsChecking;
        UpdateStatusText.Text = UpdateStatus(updates);

        if (updates.AvailableVersion is { } available)
        {
            UpdateInfo.Title = Strings.Format("UpdateAvailableTitle", available);
            UpdateInfo.Message = Strings.Format("UpdateAvailableMessage", updates.Current);
            UpdateDownloadLink.NavigateUri = UpdateChecker.ReleasePage(available);
            UpdateInfo.IsOpen = true;
        }
        else
        {
            UpdateInfo.IsOpen = false;
        }
    }

    private static string UpdateStatus(UpdateService updates)
    {
        if (!updates.CanCheck) return Strings.Get("UpdateStatusDevBuild");
        if (updates.IsChecking) return Strings.Get("UpdateStatusChecking");
        if (updates.LastStatus == UpdateCheckStatus.Failed) return Strings.Get("UpdateStatusFailed");
        if (updates.LastCheck is not { } last) return Strings.Get("UpdateStatusNever");
        string when = last.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture);
        return updates.AvailableVersion is null
            ? Strings.Format("UpdateStatusUpToDate", when)
            : Strings.Format("UpdateStatusLastCheck", when);
    }

    private async void UpdateCheckNowButton_Click(object sender, RoutedEventArgs e)
    {
        if (_services is null) return;
        await Updates.CheckNowAsync(); // never throws; the state change refreshes the panel
        RefreshUpdates();
    }
}
