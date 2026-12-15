using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.UI.Controls;
using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.UI;

/// <summary>
/// One device on the <c>TabDevices</c> tab: icon tile, name, <c>DeviceConnected</c> · LIGHTSPEED
/// (· ⚡ <c>DeviceCharging</c>), extra batteries such as <c>ExtraBatteryChargingSlot</c> 80%, and on the right the
/// battery icon with the level.
/// </summary>
internal static class DeviceCard
{
    private const double IconTileSize = 40;
    private const double DeviceGlyphSize = 20;
    private const double LevelIconSize = 20;
    private const double ExtraIconSize = 12;
    private const double PercentMinWidth = 40;

    /// <summary>Styles from DevicesView.xaml (so colors follow the window's theme) and how batteries look.</summary>
    public sealed record Styles(Style Card, Style IconTile, Style Name, Style Secondary, Style Charging, Style ChargingIcon, Style Percent, BatteryLook Look);

    public static FrameworkElement Create(WirelessDevice device, Styles styles)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(new Border
        {
            Style = styles.IconTile,
            Width = IconTileSize,
            Height = IconTileSize,
            Child = new FontIcon { Glyph = Glyphs.ForDevice(device.Kind), FontSize = DeviceGlyphSize },
        });

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
        text.Children.Add(new TextBlock { Text = device.Name, Style = styles.Name });
        text.Children.Add(CreateDetailLine(device, styles));
        foreach (var extra in device.ExtraBatteries)
            text.Children.Add(CreateExtraBatteryLine(extra, styles));
        if (device.Unconfirmed) text.Children.Add(CreateUnconfirmedLine(styles));
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var level = CreateLevel(device, styles);
        Grid.SetColumn(level, 2);
        grid.Children.Add(level);

        var card = new Border { Style = styles.Card, Child = grid };
        AutomationProperties.SetName(card, AccessibleText(device));
        ToolTipService.SetToolTip(card, device.Name);
        return card;
    }

    /// <summary><c>DeviceConnected</c> · LIGHTSPEED, followed by · ⚡ <c>DeviceCharging</c> while charging.</summary>
    private static FrameworkElement CreateDetailLine(WirelessDevice device, Styles styles)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        line.Children.Add(Secondary(DetailText(device), styles));
        if (device.Battery?.IsCharging == true)
        {
            line.Children.Add(Secondary("·", styles));
            line.Children.Add(new FontIcon { Glyph = Glyphs.Lightning, Style = styles.ChargingIcon });
            line.Children.Add(new TextBlock { Text = Strings.Get("DeviceCharging"), Style = styles.Charging });
        }
        return line;
    }

    /// <summary>🔋 <c>ExtraBatteryChargingSlot</c> 100% · <c>DeviceCharging</c>, e.g. for the spare battery in a base station's slot.</summary>
    private static FrameworkElement CreateExtraBatteryLine(ExtraBattery extra, Styles styles)
    {
        int percent = extra.State.Percent;
        bool isCharging = extra.State.IsCharging == true;
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 2, 0, 0) };
        line.Children.Add(BatteryIcon.Create(percent, isCharging, ExtraIconSize, styles.Look));
        line.Children.Add(Secondary(ExtraBatteryText(extra), styles));
        return line;
    }

    /// <summary>ⓘ <c>DeviceUnconfirmed</c>, with a tooltip (<c>DeviceUnconfirmedTooltip</c>) that asks for a report if the value looks wrong.</summary>
    private static FrameworkElement CreateUnconfirmedLine(Styles styles)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 2, 0, 0) };
        line.Children.Add(new FontIcon { Glyph = Glyphs.Info, FontSize = ExtraIconSize, Opacity = 0.8 });
        line.Children.Add(Secondary(Strings.Get("DeviceUnconfirmed"), styles));
        ToolTipService.SetToolTip(line, Strings.Get("DeviceUnconfirmedTooltip"));
        return line;
    }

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
            ToolTipService.SetToolTip(panel, Strings.Get("DeviceNoLevel"));
            return panel;
        }

        panel.Children.Add(BatteryIcon.Create(battery.Percent, battery.IsCharging == true, LevelIconSize, styles.Look));
        panel.Children.Add(new TextBlock { Text = $"{battery.Percent}%", Style = styles.Percent, MinWidth = PercentMinWidth });
        return panel;
    }

    private static string DetailText(WirelessDevice device)
    {
        string connected = Strings.Get("DeviceConnected");
        string connection = ConnectionText(device);
        return connection.Length == 0 ? connected : $"{connected} · {connection}";
    }

    private static string ExtraBatteryText(ExtraBattery extra) =>
        $"{ExtraBatteryName(extra.Kind)} {extra.State.Percent}%"
        + (extra.State.IsCharging == true ? $" · {Strings.Get("DeviceCharging")}" : "");

    private static string ExtraBatteryName(ExtraBatteryKind kind) => kind switch
    {
        ExtraBatteryKind.ChargingSlot => Strings.Get("ExtraBatteryChargingSlot"),
        ExtraBatteryKind.ChargingCase => Strings.Get("ExtraBatteryChargingCase"),
        _ => Strings.Get("ExtraBatteryOther"),
    };

    private static string ConnectionText(WirelessDevice device) => device.Connection switch
    {
        ConnectionType.BluetoothLe or ConnectionType.BluetoothClassic => Strings.Get("ConnectionBluetooth"),
        ConnectionType.UsbReceiver => device.ReceiverName ?? Strings.Get("ConnectionReceiver"),
        ConnectionType.BaseStation => Strings.Get("ConnectionBaseStation"),
        ConnectionType.UsbCable => Strings.Get("ConnectionUsbCable"),
        _ => "",
    };

    /// <summary>What a screen reader announces for the card.</summary>
    private static string AccessibleText(WirelessDevice device)
    {
        var parts = new List<string> { device.Name, DetailText(device) };
        if (device.Battery is { } battery)
        {
            parts.Add($"{battery.Percent}%");
            if (battery.IsCharging == true) parts.Add(Strings.Get("DeviceCharging"));
        }
        parts.AddRange(device.ExtraBatteries.Select(ExtraBatteryText));
        if (device.Unconfirmed) parts.Add(Strings.Get("DeviceUnconfirmed"));
        return string.Join(", ", parts);
    }

    private static TextBlock Secondary(string text, Styles styles) => new() { Text = text, Style = styles.Secondary };
}
