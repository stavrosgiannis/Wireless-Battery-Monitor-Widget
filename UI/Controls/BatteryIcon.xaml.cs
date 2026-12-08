using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Wireless_Battery_Monitor_Widget.UI.Controls;

/// <summary>
/// Battery level icon shared by the taskbar pill and the app window. The level follows the percentage;
/// low / critical levels (<see cref="BatteryLevels"/>, from the user's warning threshold) are orange / red. While charging the icon is the Windows success green with
/// a bolt. The shape is rebuilt on whole device pixels whenever the display scale changes.
/// </summary>
public sealed partial class BatteryIcon : UserControl
{
    private readonly int _percent;
    private readonly bool _isCharging;
    private readonly BatteryLevels _levels;
    private XamlRoot? _root;
    private double _scale;

    private BatteryIcon(int percent, bool isCharging, BatteryLevels levels)
    {
        InitializeComponent();
        _percent = Math.Clamp(percent, 0, 100);
        _isCharging = isCharging;
        _levels = levels;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <param name="size">Edge of the square icon box in DIP.</param>
    public static BatteryIcon Create(int percent, bool isCharging, double size, BatteryLevels levels) =>
        new(percent, isCharging, levels)
        {
            Width = size,
            Height = size,
            VerticalAlignment = VerticalAlignment.Center,
        };

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _root = XamlRoot;
        _root.Changed += OnRootChanged;
        VisualStateManager.GoToState(this, StateName(), false);
        Rebuild();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_root is not null) _root.Changed -= OnRootChanged;
        _root = null;
    }

    /// <summary>The window moved to a monitor with another scale, or the scale changed.</summary>
    private void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        if (sender.RasterizationScale != _scale) Rebuild();
    }

    private void Rebuild()
    {
        _scale = XamlRoot?.RasterizationScale ?? 1.0;
        int sizePx = (int)Math.Round(Width * _scale);
        Shape.Data = BatteryGeometry.Create(sizePx, _scale, _percent, _isCharging);
    }

    private string StateName() => _isCharging ? "Charging"
        : _levels.IsCritical(_percent) ? "Critical"
        : _levels.IsLow(_percent) ? "Low"
        : "Normal";
}
