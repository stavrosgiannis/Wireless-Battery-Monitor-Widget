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
        // The labels, not the records: XAML shows a string as it is, while an app type would need a COM
        // wrapper (and its ToString) to show up in the Native AOT build. The index maps back to _monitors.
        MonitorCombo.ItemsSource = _monitors.ConvertAll(m => m.Label);
        // The monitor of the dragged position counts in free mode; otherwise the chosen default monitor.
        string? current = Settings.PillMode == PillMode.Free && Settings.PillPosition?.MonitorId is { } dragged
            ? dragged
            : Settings.PillMonitorId;
        int selected = _monitors.FindIndex(m => m.Id == current);
        if (selected < 0) selected = _monitors.FindIndex(m => m.IsPrimary);
        if (selected < 0 && _monitors.Count > 0) selected = 0;
        MonitorCombo.SelectedIndex = selected;
        MonitorCombo.IsEnabled = _monitors.Count > 1;
    }

    private void PillModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading || _services is null) return;
        Settings.PillMode = PillModeCombo.SelectedIndex == 1 ? PillMode.Fixed : PillMode.Free;
    }

    private void MonitorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        int index = MonitorCombo.SelectedIndex;
        if (_isLoading || _services is null || index < 0 || index >= _monitors.Count) return;
        Settings.MovePillToMonitor(_monitors[index].Id);
    }

    private void ResetPositionButton_Click(object sender, RoutedEventArgs e) => Settings.ResetPillPosition();
}
