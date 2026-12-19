using Microsoft.UI.Dispatching;
using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.UI.Controls;

namespace Wireless_Battery_Monitor_Widget.UI
{
    /// <summary>
    /// The pill's settings, cached here (placement runs every 750 ms while shown) and applied live when
    /// <see cref="AppSettings.Changed"/> reports one:
    /// <list type="bullet">
    /// <item>Mode and monitor: free (dragged position) or fixed at the default spot of the chosen monitor.</item>
    /// <item>Always on top: the window stays a topmost window either way, but off stops re-asserting the
    /// z-order after the taskbar raised itself (a click on the taskbar), so the taskbar may then cover the
    /// pill until another topmost change brings it back (e.g. the app window closing). On, the taskbar
    /// also owns the pill's window, so the pill stays above it while Start or Search is open (see
    /// <see cref="PillOwner"/>); off, it has no owner.</item>
    /// <item>Hide on hover: while the cursor is over the pill it is hidden, so clicks reach the taskbar; it
    /// returns when the cursor leaves the spot, or while Ctrl is held (to click it or open its menu). The
    /// pill hears the cursor coming (pointer events, the placement tick as a fallback); its leaving (or
    /// Ctrl) is polled every 100 ms, only while the pill is hidden for it (see <see cref="PillActivity"/>).</item>
    /// <item>Interactive: off ignores clicks and drags (see TaskbarWindow.Drag.cs); the right-click menu stays.</item>
    /// <item>Battery thresholds, pulsing of low segments and the "Aussehen" settings (theme, style,
    /// content, layout, background, icon size, battery colors and orientation): the pill is rebuilt and
    /// measured again, so it keeps fitting into a free gap.</item>
    /// </list>
    /// </summary>
    public sealed partial class TaskbarWindow
    {
        private static readonly TimeSpan HoverPollInterval = TimeSpan.FromMilliseconds(100);

        private readonly DispatcherQueueTimer _hoverTimer;
        private TaskbarPillPosition? _position; // the dragged position; null: default place
        private PillMode _mode;
        private string? _monitorId;              // monitor of the default place; null: primary
        private bool _alwaysOnTop = true;
        private bool _hideOnHover;
        private bool _isInteractive = true;
        private bool _blinkWhenLow;
        private BatteryLook _look = BatteryLook.Default;
        private AppTheme _theme;
        private PillStyle _style;
        private PillContent _content;
        private PillLayout _layout;
        private int _backgroundOpacity;
        private double _iconScale = 1;
        private ConnectionEffect _effect;
        private bool _isHoverHidden;
        private bool? _hasNoRoom;

        /// <summary>
        /// Raised on the UI thread when the pill starts or stops overlapping the taskbar's buttons because
        /// no free gap is wide enough (true: no room).
        /// </summary>
        public event EventHandler<bool>? NoRoomChanged;

        /// <summary>The dragged position, unless the pill is fixed next to the tray.</summary>
        private TaskbarPillPosition? EffectivePosition => _mode == PillMode.Fixed ? null : _position;

        /// <summary>Forgets the dragged position and the monitor: back to the default place left of the tray.</summary>
        public void ResetPosition() => _settings.ResetPillPosition();

        private void LoadSettings()
        {
            _position = _settings.PillPosition;
            _mode = _settings.PillMode;
            _monitorId = _settings.PillMonitorId;
            _alwaysOnTop = _settings.AlwaysOnTop;
            _isInteractive = _settings.PillInteractive;
            _blinkWhenLow = _settings.BlinkWhenLow;
            _look = _settings.BatteryLook;
            _theme = _settings.Theme;
            _style = _settings.PillStyle;
            _content = _settings.PillContent;
            _layout = _settings.PillLayout;
            _backgroundOpacity = _settings.BackgroundOpacity;
            _iconScale = _settings.EffectiveIconScale;
            _effect = _settings.ConnectionEffect;
            SetHideOnHover(_settings.HideOnHover);
        }

        private void OnSettingChanged(object? sender, SettingChangedEventArgs e)
        {
            if (_isClosed) return;
            switch (e.Key)
            {
                case AppSettings.Keys.PillPosition or AppSettings.Keys.PillMode or AppSettings.Keys.PillMonitor
                    or AppSettings.Keys.AlwaysOnTop or AppSettings.Keys.HideOnHover or AppSettings.Keys.PillInteractive:
                    LoadSettings();
                    UpdatePlacement();
                    break;
                case var key when AppSettings.Keys.PillLook.Contains(key):
                    LoadSettings();
                    ApplyTheme();
                    Render(_monitor.Devices);
                    break;
                case AppSettings.Keys.ConnectionEffect:
                    LoadSettings();
                    break;
            }
        }

        private void SetHideOnHover(bool enabled)
        {
            _hideOnHover = enabled;
            if (!enabled) _isHoverHidden = false;
            UpdateActivity(); // the poll runs only while the pill is hidden for the cursor
        }

        /// <summary>
        /// Hides the pill while the cursor is over its spot and shows it again when the cursor leaves, or while
        /// Ctrl is held: that is the way to the pill's clicks and context menu with this option on
        /// (<see cref="PillHover"/>).
        /// </summary>
        private void CheckHover()
        {
            if (_isClosed || _isPressed || !Native.GetCursorPos(out _)) return;
            bool stepAside = PillHover.StepsAside(IsCursorOverPill(), Native.IsControlDown(), _isMenuOpen);
            if (stepAside == _isHoverHidden) return;
            if (stepAside && !_isVisible) return; // nothing to step aside for
            _isHoverHidden = stepAside;
            if (stepAside) SetVisible(false);
            else UpdatePlacement();
            UpdateActivity(); // starts the poll for the cursor leaving, or stops it
        }

        /// <summary>Raises <see cref="NoRoomChanged"/> when the state changes.</summary>
        private void ReportRoom(bool hasNoRoom)
        {
            if (_hasNoRoom == hasNoRoom) return;
            bool isFirst = _hasNoRoom is null;
            _hasNoRoom = hasNoRoom;
            if (!isFirst || hasNoRoom) NoRoomChanged?.Invoke(this, hasNoRoom);
        }
    }
}
