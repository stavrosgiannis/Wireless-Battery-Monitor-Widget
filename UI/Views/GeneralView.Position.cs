using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.UI.Views;

/// <summary>Panel "Widget-Position": mode, monitor, warning when there is no room, reset.</summary>
public sealed partial class GeneralView
{
    private List<MonitorChoice> _monitors = [];

    private void RefreshPosition()
    {
        PillModeCombo.SelectedIndex = Settings.PillMode == PillMode.Fixed ? 1 : 0;

        _monitors = MonitorChoice.FindAll();
        MonitorCombo.ItemsSource = _monitors;
        // The monitor of the dragged position counts in free mode; otherwise the chosen default monitor.
        string? current = Settings.PillMode == PillMode.Free && Settings.PillPosition?.MonitorId is { } dragged
            ? dragged
            : Settings.PillMonitorId;
        MonitorCombo.SelectedItem = _monitors.FirstOrDefault(m => m.Id == current)
            ?? _monitors.FirstOrDefault(m => m.IsPrimary)
            ?? _monitors.FirstOrDefault();
        MonitorCombo.IsEnabled = _monitors.Count > 1;
    }

    private void PillModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading || _services is null) return;
        Settings.PillMode = PillModeCombo.SelectedIndex == 1 ? PillMode.Fixed : PillMode.Free;
    }

    private void MonitorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading || _services is null || MonitorCombo.SelectedItem is not MonitorChoice choice) return;
        Settings.MovePillToMonitor(choice.Id);
    }

    private void ResetPositionButton_Click(object sender, RoutedEventArgs e) => Settings.ResetPillPosition();
}
