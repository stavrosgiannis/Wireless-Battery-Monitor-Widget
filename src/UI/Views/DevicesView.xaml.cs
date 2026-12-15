using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.UI.Controls;
using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.UI.Views;

/// <summary>
/// The <c>TabDevices</c> tab: one card per connected device, an empty state, the time of the last update and
/// <c>MissingDeviceExpander</c>. Updates reuse the card of every device that did not change and only move,
/// add or remove the others, so a live update does not rebuild (or flicker) the whole list.
/// </summary>
public sealed partial class DevicesView : UserControl
{
    private readonly Dictionary<string, (WirelessDevice Device, FrameworkElement Card)> _cards = [];
    private DeviceCard.Styles? _styles;

    public DevicesView()
    {
        InitializeComponent();
    }

    /// <summary><c>MissingDeviceButton</c> was clicked.</summary>
    public event EventHandler? CompatibilityRequested;

    /// <param name="look">Battery thresholds, colors and orientation; when they change, every card is rebuilt.</param>
    public void Render(IReadOnlyList<WirelessDevice> devices, DateTime? lastUpdated, BatteryLook look)
    {
        if (_styles is null || _styles.Look != look)
        {
            _styles = LoadStyles(look);
            _cards.Clear();
        }
        var styles = _styles;
        var wanted = new List<FrameworkElement>(devices.Count);
        var next = new Dictionary<string, (WirelessDevice, FrameworkElement)>(devices.Count);
        foreach (var device in devices)
        {
            if (next.ContainsKey(device.Id)) continue; // one card per id: an element can only be shown once
            var card = _cards.TryGetValue(device.Id, out var known) && known.Device == device
                ? known.Card
                : DeviceCard.Create(device, styles);
            wanted.Add(card);
            next[device.Id] = (device, card);
        }
        _cards.Clear();
        foreach (var (id, entry) in next) _cards[id] = entry;

        SyncChildren(DeviceList.Children, wanted);
        DeviceList.Visibility = devices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyState.Visibility = devices.Count > 0 ? Visibility.Collapsed : Visibility.Visible;

        StatusText.Text = lastUpdated is DateTime at
            ? Strings.Format("DevicesUpdatedAt", at)
            : Strings.Get("DevicesSearching");
    }

    public void ShowRefreshing() => StatusText.Text = Strings.Get("DevicesRefreshing");

    /// <summary>Makes <paramref name="children"/> equal to <paramref name="wanted"/> with as few changes as possible.</summary>
    private static void SyncChildren(UIElementCollection children, List<FrameworkElement> wanted)
    {
        for (int i = 0; i < wanted.Count; i++)
        {
            if (i < children.Count && ReferenceEquals(children[i], wanted[i])) continue;
            int existing = children.IndexOf(wanted[i]);
            if (existing >= 0) children.Move((uint)existing, (uint)i);
            else children.Insert(i, wanted[i]);
        }
        // Everything still wanted now sits in front; what is left behind is gone.
        while (children.Count > wanted.Count) children.RemoveAt(children.Count - 1);
    }

    private DeviceCard.Styles LoadStyles(BatteryLook look) => new(
        Card: GetStyle("DeviceCardStyle"),
        IconTile: GetStyle("DeviceIconTileStyle"),
        Name: GetStyle("DeviceNameStyle"),
        Secondary: GetStyle("DeviceSecondaryStyle"),
        Charging: GetStyle("DeviceChargingStyle"),
        ChargingIcon: GetStyle("DeviceChargingIconStyle"),
        Percent: GetStyle("DevicePercentStyle"),
        Look: look);

    private Style GetStyle(string key) => (Style)Resources[key];

    private void MissingDeviceButton_Click(object sender, RoutedEventArgs e) =>
        CompatibilityRequested?.Invoke(this, EventArgs.Empty);
}
