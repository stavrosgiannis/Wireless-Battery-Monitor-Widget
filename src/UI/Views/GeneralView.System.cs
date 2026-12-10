using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Wireless_Battery_Monitor_Widget.Services;
using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.UI.Views;

/// <summary>Panel "System": start with Windows, language (needs a restart), reset all settings.</summary>
public sealed partial class GeneralView
{
    private void RefreshSystem()
    {
        AutostartToggle.IsOn = Settings.StartWithWindows;
        AutostartBlockedLink.Visibility = Settings.IsStartWithWindowsBlockedByUser ? Visibility.Visible : Visibility.Collapsed;
        LanguageCombo.SelectedIndex = Settings.Language switch
        {
            AppLanguage.German => 1,
            AppLanguage.English => 2,
            _ => 0,
        };
        RestartInfo.IsOpen = Settings.Language != LanguageService.Active;
    }

    private async void AutostartToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isLoading || _services is null) return;
        await Settings.SetStartWithWindowsAsync(AutostartToggle.IsOn);
        Refresh(); // shows the real state, e.g. when Windows refused
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading || _services is null) return;
        Settings.Language = LanguageCombo.SelectedIndex switch
        {
            1 => AppLanguage.German,
            2 => AppLanguage.English,
            _ => AppLanguage.Automatic,
        };
        RestartInfo.IsOpen = Settings.Language != LanguageService.Active;
    }

    private void RestartNowButton_Click(object sender, RoutedEventArgs e) => _services?.Restart();

    private void ResetSettingsConfirm_Click(object sender, RoutedEventArgs e)
    {
        ResetSettingsFlyout.Hide();
        Settings.ResetToDefaults();
    }
}
