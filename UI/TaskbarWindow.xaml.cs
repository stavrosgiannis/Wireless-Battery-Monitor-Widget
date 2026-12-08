using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.Graphics;
using WinUIEx;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.UI.Controls;

namespace Wireless_Battery_Monitor_Widget.UI
{
    /// <summary>
    /// Borderless, transparent, always-on-top window that sits on the taskbar (by default just left of
    /// the notification area) and shows one segment per device with a known battery level.
    /// Windows 11 has no API for third-party taskbar content, so we overlay it.
    /// Where it goes, on which monitor's taskbar and clear of the shell's own buttons, is decided in
    /// TaskbarWindow.Placement.cs. A click opens the flyout; dragging moves the pill along the taskbars
    /// (TaskbarWindow.Drag.cs).
    /// </summary>
    public sealed partial class TaskbarWindow : Window
    {
        private const double SegmentHeight = 36;     // DIPs, taskbar is 48 DIPs high
        private static readonly TimeSpan PlacementInterval = TimeSpan.FromMilliseconds(750);

        private readonly nint _hwnd;
        private readonly BatteryMonitor _monitor;
        private readonly Action<RectInt32> _onSegmentClick;
        private readonly TaskbarPillPositionSettings _positionSettings;
        private TaskbarPillPosition? _position; // null: default place left of the tray
        private readonly DispatcherQueueTimer _placementTimer;
        private readonly DispatcherQueueTimer _occupancySettleTimer;
        private readonly WinEventWatcher _shellWatcher;
        private readonly TaskbarOccupancy _occupancy;
        private RectInt32 _lastBounds;
        private bool _hasContent;
        private bool _isVisible;
        private bool _isClosed;

        /// <param name="onSegmentClick">Called with the pill's screen bounds when it is clicked (opens the flyout above it).</param>
        public TaskbarWindow(BatteryMonitor monitor, TaskbarPillPositionSettings positionSettings, Action<RectInt32> onSegmentClick)
        {
            InitializeComponent();
            _monitor = monitor;
            _onSegmentClick = onSegmentClick;
            _positionSettings = positionSettings;
            _position = positionSettings.Load();

            _hwnd = Win32Interop.GetWindowFromWindowId(AppWindow.Id);

            SystemBackdrop = new TransparentTintBackdrop();

            var presenter = OverlappedPresenter.Create();
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
            AppWindow.SetPresenter(presenter);
            AppWindow.IsShownInSwitchers = false;
            Native.MakeOverlayWindow(_hwnd);

            ApplyTaskbarTheme();
            InitializeDrag();
            _occupancy = new TaskbarOccupancy(DispatcherQueue, UpdatePlacement);

            // The pill's natural width changes with its content; resize the window to match.
            Pill.SizeChanged += (_, _) => UpdatePlacement();

            _monitor.DevicesChanged += OnDevicesChanged;
            Closed += (_, _) =>
            {
                _isClosed = true;
                _monitor.DevicesChanged -= OnDevicesChanged;
                _placementTimer?.Stop();
                _occupancySettleTimer?.Stop();
                _shellWatcher?.Dispose();
                _occupancy.Dispose();
            };

            // The taskbar re-asserts its own z-order when clicked, can move or resize, Explorer can
            // restart, and full-screen apps come and go, so placement is re-checked regularly. It's cheap.
            _placementTimer = DispatcherQueue.CreateTimer();
            _placementTimer.Interval = PlacementInterval;
            _placementTimer.Tick += (_, _) =>
            {
                ApplyTaskbarTheme();
                UpdatePlacement();
                if (++_ticksSinceOccupancyRefresh >= OccupancyRefreshTicks) RefreshOccupancy();
            };
            _placementTimer.Start();

            // An app that opens or closes usually changes the foreground window, and its taskbar button
            // appears or vanishes shortly after, with an animation: re-scan the taskbar buttons then,
            // and once more when the animation is surely over.
            _occupancySettleTimer = DispatcherQueue.CreateTimer();
            _occupancySettleTimer.Interval = OccupancySettleDelay;
            _occupancySettleTimer.Tick += (timer, _) =>
            {
                RefreshOccupancy();
                if (--_settleScansLeft <= 0) timer.Stop();
            };

            // Clicking the taskbar (e.g. right after the flyout closes) activates it, and the shell then
            // raises it above every other topmost window, which would hide the pill until the next
            // timer tick. React to foreground changes at once instead; UpdatePlacement re-asserts topmost
            // and re-checks the full-screen state for the new foreground window.
            _shellWatcher = new WinEventWatcher(_ =>
                {
                    if (_isClosed) return;
                    UpdatePlacement();
                    _settleScansLeft = OccupancySettleScans;
                    _occupancySettleTimer.Stop();
                    _occupancySettleTimer.Start();
                },
                WinEventWatcher.EVENT_SYSTEM_FOREGROUND);

            Render(_monitor.Devices);
        }

        private void OnDevicesChanged(object? sender, IReadOnlyList<WirelessDevice> devices) =>
            DispatcherQueue.TryEnqueue(() => Render(devices));

        private void Render(IReadOnlyList<WirelessDevice> devices)
        {
            if (_isClosed) return; // a queued update may arrive after the window was closed
            DevicePanel.Children.Clear();
            foreach (var device in devices.Where(d => d.Battery is not null))
            {
                if (DevicePanel.Children.Count > 0)
                    DevicePanel.Children.Add(new Rectangle { Style = (Style)Root.Resources["SegmentDividerStyle"] });
                DevicePanel.Children.Add(CreateSegment(device));
            }

            bool hadContent = _hasContent;
            _hasContent = DevicePanel.Children.Count > 0;
            if (_isPressed) ShowToolTips(false); // new segments while the pill is held
            if (_hasContent && !hadContent) RefreshOccupancy(all: true);
            UpdatePlacement();
        }

        private FrameworkElement CreateSegment(WirelessDevice device)
        {
            int percent = device.Battery?.Percent ?? 0;
            bool charging = device.Battery?.IsCharging == true;

            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
            };
            content.Children.Add(new FontIcon { Glyph = Glyphs.ForDevice(device.Kind), FontSize = 15 });

            content.Children.Add(BatteryIcon.Create(percent, charging, 17));

            content.Children.Add(new TextBlock
            {
                Text = $"{percent}%",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
            });

            var segment = new Border
            {
                Child = content,
                Height = SegmentHeight - 6, // minus pill padding and border
                Padding = new Thickness(8, 0, 8, 0),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Colors.Transparent),
            };

            // Kept in Tag too: tooltips are taken off while the pill is held or dragged (ShowToolTips).
            segment.Tag = $"{device.Name} · {percent}%" + (charging ? " · lädt" : "")
                + string.Concat(device.ExtraBatteries.Select(extra => $" · {ExtraBatteryShortText(extra.Kind)} {extra.State.Percent}%"));
            ToolTipService.SetToolTip(segment, segment.Tag);
            segment.PointerEntered += (s, _) =>
            {
                var b = (Border)s;
                b.Background = new SolidColorBrush(b.ActualTheme == ElementTheme.Light
                    ? ColorHelper.FromArgb(0x0F, 0, 0, 0)
                    : ColorHelper.FromArgb(0x15, 255, 255, 255));
            };
            segment.PointerExited += (s, _) =>
                ((Border)s).Background = new SolidColorBrush(Colors.Transparent);

            return segment;
        }

        private static string ExtraBatteryShortText(ExtraBatteryKind kind) => kind switch
        {
            ExtraBatteryKind.ChargingSlot => "Basis",
            ExtraBatteryKind.ChargingCase => "Case",
            _ => "Zusatzakku",
        };

        /// <summary>Forgets the dragged position and returns the pill to its default place left of the tray.</summary>
        public void ResetPosition()
        {
            _positionSettings.Clear();
            _position = null;
            UpdatePlacement();
        }

        private void SetVisible(bool visible)
        {
            if (visible == _isVisible) return;
            if (visible) AppWindow.Show(false); // show without taking focus
            else AppWindow.Hide();
            _isVisible = visible;
        }

        /// <summary>The taskbar follows the Windows mode (not the app mode), so we do too.</summary>
        private void ApplyTaskbarTheme() => SystemTheme.Apply(Root);
    }
}
