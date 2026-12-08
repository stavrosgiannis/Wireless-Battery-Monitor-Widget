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
    /// Only the taskbar of the primary monitor (Shell_TrayWnd) is used.
    /// A click opens the flyout; dragging moves the pill along the taskbar (TaskbarWindow.Drag.cs).
    /// </summary>
    public sealed partial class TaskbarWindow : Window
    {
        private const double SegmentHeight = 36;     // DIPs, taskbar is 48 DIPs high
        private const double GapToTray = 4;           // DIPs between pill and tray area
        private const double FallbackTrayWidth = 300; // DIPs, used if the tray area can't be found
        private static readonly TimeSpan PlacementInterval = TimeSpan.FromMilliseconds(750);

        private readonly nint _hwnd;
        private readonly BatteryMonitor _monitor;
        private readonly Action _onSegmentClick;
        private readonly TaskbarPillPositionSettings _positionSettings;
        private TaskbarPillPosition? _position; // null: default place left of the tray
        private readonly DispatcherQueueTimer _placementTimer;
        private readonly WinEventWatcher _shellWatcher;
        private RectInt32 _lastBounds;
        private bool _hasContent;
        private bool _isVisible;
        private bool _isClosed;

        /// <param name="onSegmentClick">Called when the pill is clicked (opens the flyout).</param>
        public TaskbarWindow(BatteryMonitor monitor, TaskbarPillPositionSettings positionSettings, Action onSegmentClick)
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

            // The pill's natural width changes with its content; resize the window to match.
            Pill.SizeChanged += (_, _) => UpdatePlacement();

            _monitor.DevicesChanged += OnDevicesChanged;
            Closed += (_, _) =>
            {
                _isClosed = true;
                _monitor.DevicesChanged -= OnDevicesChanged;
                _placementTimer?.Stop();
                _shellWatcher?.Dispose();
            };

            // The taskbar re-asserts its own z-order when clicked, can move or resize, Explorer can
            // restart, and full-screen apps come and go, so placement is re-checked regularly. It's cheap.
            _placementTimer = DispatcherQueue.CreateTimer();
            _placementTimer.Interval = PlacementInterval;
            _placementTimer.Tick += (_, _) =>
            {
                ApplyTaskbarTheme();
                UpdatePlacement();
            };
            _placementTimer.Start();

            // Clicking the taskbar (e.g. right after the flyout closes) activates it, and the shell then
            // raises it above every other topmost window, which would hide the pill until the next
            // timer tick. React to foreground changes at once instead; UpdatePlacement re-asserts topmost
            // and re-checks the full-screen state for the new foreground window.
            _shellWatcher = new WinEventWatcher(_ => { if (!_isClosed) UpdatePlacement(); },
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

            _hasContent = DevicePanel.Children.Count > 0;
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

            ToolTipService.SetToolTip(segment, $"{device.Name} · {percent}%" + (charging ? " · lädt" : "")
                + string.Concat(device.ExtraBatteries.Select(extra => $" · {ExtraBatteryShortText(extra.Kind)} {extra.State.Percent}%")));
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

        private void UpdatePlacement()
        {
            // While the pill is held or dragged, the drag owns the window position.
            if (_isClosed || _isPressed) return;

            // Re-found every time, so an Explorer restart is picked up on the next tick.
            nint taskbar = Native.FindWindow("Shell_TrayWnd", null);
            if (!_hasContent || !TryGetVisibleTaskbar(taskbar, out var tb) || Native.IsFullScreenAppActive(taskbar))
            {
                SetVisible(false);
                return;
            }

            // Physical pixels per DIP on the taskbar's monitor; follows DPI changes.
            double scale = Native.GetDpiForWindow(taskbar) / 96.0;

            // Size the window to the pill's natural width.
            Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (Root.DesiredSize.Width <= 0)
            {
                SetVisible(false);
                return;
            }
            int width = (int)Math.Ceiling(Root.DesiredSize.Width * scale);
            int height = (int)Math.Ceiling((SegmentHeight + 4) * scale);

            // Right edge = left edge of the notification area (clock, tray icons).
            int right;
            nint tray = Native.FindWindowEx(taskbar, 0, "TrayNotifyWnd", null);
            if (tray != 0 && Native.GetWindowRect(tray, out var trayRect) && trayRect.Width > 0)
                right = trayRect.Left;
            else
                right = tb.Right - (int)(FallbackTrayWidth * scale);

            int left = _position?.ToWindowLeft(tb.Left, tb.Right, width, scale)
                ?? right - width - (int)(GapToTray * scale);
            var bounds = new RectInt32(
                left,
                tb.Top + (tb.Height - height) / 2,
                width,
                height);

            if (Native.RestoreIfMinimized(_hwnd)) _lastBounds = default; // re-apply the bounds below
            if (!bounds.Equals(_lastBounds))
            {
                AppWindow.MoveAndResize(bounds);
                _lastBounds = bounds;
            }

            SetVisible(true);
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }

        /// <summary>
        /// The taskbar counts as visible when it is shown and lies completely on its monitor;
        /// an auto-hidden taskbar is moved (almost) off-screen.
        /// </summary>
        private static bool TryGetVisibleTaskbar(nint taskbar, out Native.RECT rect)
        {
            rect = default;
            if (taskbar == 0 || !Native.IsWindowVisible(taskbar) || !Native.GetWindowRect(taskbar, out rect))
                return false;
            if (!Native.TryGetMonitorRect(taskbar, out var monitor)) return true;
            return rect.Left >= monitor.Left && rect.Right <= monitor.Right
                && rect.Top >= monitor.Top && rect.Bottom <= monitor.Bottom;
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
