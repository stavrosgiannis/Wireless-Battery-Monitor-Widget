using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Wireless_Battery_Monitor_Widget.UI.Views;

/// <summary>Panel "Benachrichtigungen": warning threshold (slider, number, quick picks) and a test notification.</summary>
public sealed partial class GeneralView
{
    private void RefreshThreshold()
    {
        int threshold = Settings.LowBatteryThreshold;
        ThresholdSlider.Value = threshold;
        ThresholdBox.Value = threshold;
    }

    private void ThresholdSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => SetThreshold(e.NewValue);

    private void ThresholdBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args) => SetThreshold(args.NewValue);

    private void QuickPick_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            SetThreshold(value);
    }

    /// <summary>Stores the threshold; the change event then moves slider and number box to match.</summary>
    private void SetThreshold(double value)
    {
        if (_isLoading || _services is null || double.IsNaN(value)) return;
        Settings.LowBatteryThreshold = (int)Math.Round(value);
        RefreshThresholdNow();
    }

    /// <summary>Keeps slider and box in step right away (the change event arrives a moment later).</summary>
    private void RefreshThresholdNow()
    {
        _isLoading = true;
        try
        {
            RefreshThreshold();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void TestNotificationButton_Click(object sender, RoutedEventArgs e)
    {
        bool shown = _services!.ShowTestNotification();
        TestNotificationStatus.Text = Strings.Get(shown ? "TestNotificationSent" : "TestNotificationFailed");
    }
}
