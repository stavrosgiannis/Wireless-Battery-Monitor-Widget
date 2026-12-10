using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.Graphics;
using WinUIEx;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.Services.Settings;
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
        private readonly Func<bool> _isQuiet;
        private readonly AppSettings _settings;
        private readonly DispatcherQueueTimer _placementTimer;
        private readonly DispatcherQueueTimer _occupancySettleTimer;
        private readonly WinEventWatcher _shellWatcher;
        private readonly TaskbarOccupancy _occupancy;
        private RectInt32 _lastBounds;
        private bool _hasContent;
        private bool _isVisible;
        private bool _isClosed;

        /// <param name="onSegmentClick">Called with the pill's screen bounds when it is clicked (opens the flyout above it).</param>
        /// <param name="isQuiet">True while devices come and go anyway (start, resume): no connect effects.</param>
        public TaskbarWindow(BatteryMonitor monitor, AppSettings settings, Action<RectInt32> onSegmentClick, Func<bool> isQuiet)
        {
            InitializeComponent();
            _monitor = monitor;
            _onSegmentClick = onSegmentClick;
            _isQuiet = isQuiet;
            _settings = settings;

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

            _hoverTimer = DispatcherQueue.CreateTimer();
            _hoverTimer.Interval = HoverPollInterval;
            _hoverTimer.Tick += (_, _) => CheckHover();
            LoadSettings();
            ApplyTheme();
            InitializeDrag();
            _occupancy = new TaskbarOccupancy(DispatcherQueue, UpdatePlacement);

            // The pill's natural width changes with its content; resize the window to match.
            Pill.SizeChanged += (_, _) => UpdatePlacement();

            _monitor.DevicesChanged += OnDevicesChanged;
            _settings.Changed += OnSettingChanged;
            Closed += (_, _) =>
            {
                _isClosed = true;
                _monitor.DevicesChanged -= OnDevicesChanged;
                _settings.Changed -= OnSettingChanged;
                _placementTimer?.Stop();
                _hoverTimer.Stop();
                _occupancySettleTimer?.Stop();
                _ghostTimer?.Stop();
                _shellWatcher?.Dispose();
                _occupancy.Dispose();
            };

            // The taskbar re-asserts its own z-order when clicked, can move or resize, Explorer can
            // restart, and full-screen apps come and go, so placement is re-checked regularly. It's cheap.
            _placementTimer = DispatcherQueue.CreateTimer();
            _placementTimer.Interval = PlacementInterval;
            _placementTimer.Tick += (_, _) =>
            {
                if (ApplyTheme()) Render(_monitor.Devices);
                if (!IsCursorOverPill()) EndAllHover();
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

        /// <summary>
        /// Rebuilds the pill for the devices with a known level (and the ghosts of devices that just went),
        /// in the arrangement shown so far when it is still a candidate; placement then picks the one that
        /// fits (TaskbarWindow.Placement.cs).
        /// </summary>
        private void Render(IReadOnlyList<WirelessDevice> devices)
        {
            if (_isClosed) return; // a queued update may arrive after the window was closed
            var shown = devices.Where(d => d.Battery is not null).DistinctBy(d => d.Id).ToList();
            NoticeConnections(shown);
            _items = PillItems(shown);
            _candidates = Arrangements(_items.Count);
            _candidateWidths.Clear();
            _accent = new SolidColorBrush(AccentColor());
            ApplyChrome();
            ShowArrangement(_applied is { } applied && _candidates.Contains(applied) ? applied : _candidates[0], animate: true);

            bool hadContent = _hasContent;
            _hasContent = _items.Count > 0;
            if (_isPressed) ShowToolTips(false); // new segments while the pill is held
            if (_hasContent && !hadContent) RefreshOccupancy(all: true);
            UpdatePlacement();
        }

        private void SetVisible(bool visible)
        {
            if (visible == _isVisible) return;
            if (visible) AppWindow.Show(false); // show without taking focus
            else AppWindow.Hide();
            _isVisible = visible;
        }

        /// <summary>
        /// The chosen theme; "Wie Windows" follows the Windows mode (like the taskbar, not the app mode).
        /// True when it changed (the background plate's color depends on it).
        /// </summary>
        private bool ApplyTheme()
        {
            var before = Root.RequestedTheme;
            SystemTheme.Apply(Root, _theme);
            return Root.RequestedTheme != before;
        }
    }
}
