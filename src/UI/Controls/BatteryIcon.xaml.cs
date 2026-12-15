using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.UI.Controls;

/// <summary>
/// Battery level icon shared by the taskbar pill and the app window. The level follows the percentage;
/// low / critical levels (<see cref="BatteryLevels"/>, from the user's warning threshold) are orange / red
/// unless the user picked other colors (<see cref="BatteryPalette"/>). While charging the icon is the
/// Windows success green with a bolt. Horizontal or vertical (<see cref="BatteryLook.IsVertical"/>).
/// The shape is rebuilt on whole device pixels whenever the display scale changes.
/// </summary>
public sealed partial class BatteryIcon : UserControl
{
    private readonly int _percent;
    private readonly bool _isCharging;
    private readonly BatteryLook _look;
    private XamlRoot? _root;
    private double _scale;

    private BatteryIcon(int percent, bool isCharging, BatteryLook look)
    {
        InitializeComponent();
        _percent = Math.Clamp(percent, 0, 100);
        _isCharging = isCharging;
        _look = look;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <param name="size">Edge of the square icon box in DIP.</param>
    public static BatteryIcon Create(int percent, bool isCharging, double size, BatteryLook look) =>
        new(percent, isCharging, look)
        {
            Width = size,
            Height = size,
            VerticalAlignment = VerticalAlignment.Center,
        };

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _root = XamlRoot;
        _root.Changed += OnRootChanged;
        ApplyColor();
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
        Shape.Data = BatteryGeometry.Create(sizePx, _scale, _percent, _isCharging, _look.IsVertical);
    }

    /// <summary>The level's state color, or the user's color for it (set directly, in the "Normal" state).</summary>
    private void ApplyColor()
    {
        var (state, custom) = _isCharging ? ("Charging", null)
            : _look.Levels.IsCritical(_percent) ? ("Critical", _look.Palette.Low)
            : _look.Levels.IsLow(_percent) ? ("Low", _look.Palette.Medium)
            : ("Normal", _look.Palette.High);
        VisualStateManager.GoToState(this, custom is null ? state : "Normal", false);
        if (custom is { } color) Shape.Fill = new SolidColorBrush(color);
    }
}
