using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.UI.Controls;

namespace Wireless_Battery_Monitor_Widget.UI;

/// <summary>One device row: icon, name, connection / charging line, optional spare battery, level.</summary>
internal static class FlyoutRow
{
    /// <summary>Styles from the flyout's XAML, so colors follow its theme.</summary>
    public sealed record Styles(Style Secondary, Style ChargingIcon);

    public static FrameworkElement Create(WirelessDevice device, Styles styles)
    {
        var grid = new Grid { Padding = new Thickness(12, 8, 12, 8), ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(new FontIcon
        {
            Glyph = Glyphs.ForDevice(device.Kind),
            FontSize = 20,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = device.Name, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(CreateDetailLine(device, styles));
        foreach (var extra in device.ExtraBatteries)
            text.Children.Add(CreateExtraBatteryLine(extra, styles));
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var level = CreateLevel(device, styles);
        Grid.SetColumn(level, 2);
        grid.Children.Add(level);

        ToolTipService.SetToolTip(grid, device.Name);
        return grid;
    }

    /// <summary>"LIGHTSPEED · ⚡ lädt" in small secondary text.</summary>
    private static FrameworkElement CreateDetailLine(WirelessDevice device, Styles styles)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        line.Children.Add(Secondary(ConnectionText(device), styles));
        if (device.Battery?.IsCharging == true)
        {
            line.Children.Add(Secondary("·", styles));
            line.Children.Add(new FontIcon { Glyph = Glyphs.Lightning, Style = styles.ChargingIcon });
            line.Children.Add(Secondary("lädt", styles));
        }
        return line;
    }

    /// <summary>"🔋 Akku in der Basis 100% · lädt", e.g. for the spare battery in a base station's slot.</summary>
    private static FrameworkElement CreateExtraBatteryLine(ExtraBattery extra, Styles styles)
    {
        int percent = extra.State.Percent;
        bool isCharging = extra.State.IsCharging == true;
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        line.Children.Add(BatteryIcon.Create(percent, isCharging, 12));
        line.Children.Add(Secondary($"{ExtraBatteryText(extra.Kind)} {percent}%" + (isCharging ? " · lädt" : ""), styles));
        return line;
    }

    private static string ExtraBatteryText(ExtraBatteryKind kind) => kind switch
    {
        ExtraBatteryKind.ChargingSlot => "Akku in der Basis",
        ExtraBatteryKind.ChargingCase => "Ladecase",
        _ => "Zusatzakku",
    };

    private static FrameworkElement CreateLevel(WirelessDevice device, Styles styles)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (device.Battery is not { } battery)
        {
            panel.Children.Add(Secondary("–", styles));
            ToolTipService.SetToolTip(panel, "Kein Akkuwert verfügbar");
            return panel;
        }

        panel.Children.Add(BatteryIcon.Create(battery.Percent, battery.IsCharging == true, 20));
        panel.Children.Add(new TextBlock
        {
            Text = $"{battery.Percent}%",
            FontWeight = FontWeights.SemiBold,
            MinWidth = 36,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        });
        return panel;
    }

    private static string ConnectionText(WirelessDevice device) => device.Connection switch
    {
        ConnectionType.BluetoothLe or ConnectionType.BluetoothClassic => "Bluetooth",
        ConnectionType.UsbReceiver => device.ReceiverName ?? "Funkempfänger",
        ConnectionType.BaseStation => "Basisstation",
        ConnectionType.UsbCable => "USB-Kabel",
        _ => "",
    };

    private static TextBlock Secondary(string text, Styles styles) => new() { Text = text, Style = styles.Secondary };
}
