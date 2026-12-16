using Microsoft.UI.Xaml;
using Wireless_Battery_Monitor_Widget.Services.Updates;

namespace Wireless_Battery_Monitor_Widget.UI.Views;

/// <summary>
/// Panel "System", update check: the switch (in the toggle table), when GitHub was last asked, "Jetzt
/// prüfen", and while a newer version exists a compact hint with "Installieren" (download progress, or why
/// it failed) and a link to the release notes.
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
            UpdateNoticeTitle.Text = Strings.Format("UpdateAvailableTitle", available);
            UpdateNotesLinkText.Text = Strings.Get("UpdateNotesLink");
            UpdateNotesLink.NavigateUri = UpdateChecker.ReleasePage(available);

            // Without self-update (never expected) the link to the release page is all there is.
            // While downloading the progress bar takes its place.
            UpdateInstallButton.Visibility = updates.CanInstall && !updates.IsInstalling ? Visibility.Visible : Visibility.Collapsed;
            UpdateProgress.Visibility = updates.IsInstalling ? Visibility.Visible : Visibility.Collapsed;
            UpdateProgress.IsIndeterminate = updates.InstallProgress is null;
            UpdateProgress.Value = (updates.InstallProgress ?? 0) * 100;

            if (updates.IsInstalling)
            {
                VisualStateManager.GoToState(this, "UpdateBusy", false);
                UpdateNoticeMessage.Text = updates.InstallProgress is { } progress
                    ? Strings.Format("UpdateDownloading", Math.Round(progress * 100))
                    : Strings.Get("UpdateDownloadingStart");
            }
            else if (updates.LastInstallError is { } error)
            {
                VisualStateManager.GoToState(this, "UpdateFailed", false);
                UpdateNoticeMessage.Text = Strings.Get(UpdateErrorText.ResourceKey(error));
            }
            else
            {
                VisualStateManager.GoToState(this, "UpdateSuccess", false);
                UpdateNoticeMessage.Text = Strings.Format("UpdateAvailableMessage", updates.Current);
            }
            UpdateNotice.Visibility = Visibility.Visible;
        }
        else
        {
            UpdateNotice.Visibility = Visibility.Collapsed;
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

    private void UpdateInstallButton_Click(object sender, RoutedEventArgs e)
    {
        if (_services is null || !Updates.CanInstall) return;
        _ = Updates.InstallAsync(); // never throws; the state changes refresh the panel
    }
}
