using Microsoft.UI.Dispatching;
using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.UI.Controls;

namespace Wireless_Battery_Monitor_Widget.UI
{
    /// <summary>
    /// The pill's settings, cached here (placement runs every 750 ms) and applied live when
    /// <see cref="AppSettings.Changed"/> reports one:
    /// <list type="bullet">
    /// <item>Mode and monitor: free (dragged position) or fixed at the default spot of the chosen monitor.</item>
    /// <item>Always on top: the window stays a topmost window either way, but off stops re-asserting the
    /// z-order after the taskbar raised itself (a click on the taskbar), so the taskbar may then cover the
    /// pill until another topmost change brings it back (e.g. the app window closing).</item>
    /// <item>Hide on hover: while the cursor is over the pill it is hidden, so clicks reach the taskbar; it
    /// returns when the cursor leaves the spot (cursor polled every 100 ms, only while the option is on).</item>
    /// <item>Interactive: off ignores clicks and drags (see TaskbarWindow.Drag.cs).</item>
    /// <item>Battery thresholds and pulsing of low segments: the segments are rebuilt.</item>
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
        private BatteryLevels _levels = BatteryLevels.Default;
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
            _levels = _settings.BatteryLevels;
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
                case AppSettings.Keys.LowBatteryThreshold or AppSettings.Keys.BlinkWhenLow:
                    LoadSettings();
                    Render(_monitor.Devices);
                    break;
            }
        }

        private void SetHideOnHover(bool enabled)
        {
            _hideOnHover = enabled;
            if (enabled)
            {
                _hoverTimer.Start();
                return;
            }
            _hoverTimer.Stop();
            _isHoverHidden = false;
        }

        /// <summary>Hides the pill while the cursor is over its spot and shows it again when the cursor leaves.</summary>
        private void CheckHover()
        {
            if (_isClosed || _isPressed || !Native.GetCursorPos(out var cursor)) return;
            var b = _lastBounds;
            bool isOver = cursor.X >= b.X && cursor.X < b.X + b.Width && cursor.Y >= b.Y && cursor.Y < b.Y + b.Height;
            if (isOver == _isHoverHidden) return;
            if (isOver && !_isVisible) return; // nothing to step aside for
            _isHoverHidden = isOver;
            if (isOver) SetVisible(false);
            else UpdatePlacement();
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
