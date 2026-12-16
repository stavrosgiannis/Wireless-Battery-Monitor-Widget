using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.UI
{
    /// <summary>
    /// Click vs. drag on the pill. A press that moves less than the system drag threshold is a click
    /// (opens the flyout); beyond it, the pill follows the mouse along the taskbar under the cursor, also
    /// onto another monitor's taskbar (resized for its DPI), but only into gaps between the shell's own
    /// buttons: over a button it stays at the nearest free spot. The new place is saved on release.
    /// In fixed mode a press is always a click; when the pill is not interactive, presses are ignored.
    /// A right click opens the context menu, also when the pill is not interactive: it is the way to the app's
    /// functions (window, refresh, autostart, position, update, quit) since there is no tray icon.
    /// Positions are taken from the screen cursor in physical pixels, because the window moves under the
    /// pointer while dragging. Pointer moves alone are not enough: with the window moving under the
    /// pointer, some are dropped, so while the button is held the cursor is also checked once per frame.
    /// </summary>
    public sealed partial class TaskbarWindow
    {
        private const uint SWP_MOVE_AND_SIZE = Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER;

        private bool _isPressed;  // left button down on the pill; placement is suspended
        private bool _isDragging; // moved beyond the drag threshold since the press
        private Native.POINT _pressCursor;
        private double _grabFraction; // where the pill was grabbed, as a fraction of its width
        private Taskbar? _dragTaskbar; // the taskbar the pill is on while dragging
        private InputCursor? _dragCursor;
        private bool _isMenuOpen; // the context menu is open: the pill doesn't step aside for the cursor

        private void InitializeDrag()
        {
            Root.PointerPressed += OnPointerPressed;
            Root.PointerMoved += OnPointerMoved;
            Root.PointerReleased += OnPointerReleased;
            Root.PointerExited += (_, _) => EndAllHover();
            Root.PointerCaptureLost += (_, _) => EndPress(save: _isDragging);
            Root.PointerCanceled += (_, _) => EndPress(save: _isDragging);
            Root.RightTapped += OnRightTapped;
        }

        private void OnRightTapped(object sender, RightTappedRoutedEventArgs e)
        {
            e.Handled = true;
            if (_isPressed || _isMenuOpen) return; // dragging, or the menu is already up
            // After the input handler: the menu runs its own modal message loop until it closes.
            DispatcherQueue.TryEnqueue(ShowMenu);
        }

        private void ShowMenu()
        {
            if (_isClosed || _isMenuOpen) return;
            _isMenuOpen = true;
            ShowToolTips(false); // an open segment tooltip would cover the menu
            try
            {
                _onMenuRequested();
            }
            finally
            {
                _isMenuOpen = false;
                if (!_isClosed)
                {
                    ShowToolTips(true);
                    if (_hideOnHover) CheckHover(); // step aside again if the cursor is still there
                }
            }
        }

        private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
        {
            // Not interactive: clicks and drags are ignored (the window opens from the context menu).
            if (!_isInteractive || _isPressed || _pillTaskbar is null || !e.GetCurrentPoint(Root).Properties.IsLeftButtonPressed) return;
            if (!Native.GetCursorPos(out _pressCursor) || !Native.GetWindowRect(_hwnd, out var window)) return;

            _grabFraction = window.Width > 0 ? Math.Clamp((_pressCursor.X - window.Left) / (double)window.Width, 0, 1) : 0.5;
            _dragTaskbar = _pillTaskbar;
            _isPressed = true;
            _isDragging = false;
            ShowToolTips(false); // an open tooltip would stay behind where the drag started
            CompositionTarget.Rendering += OnPressFrame;
            Root.CapturePointer(e.Pointer);
            e.Handled = true;
        }

        private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (!_isPressed) return;
            TrackCursor();
            e.Handled = true;
        }

        private void OnPressFrame(object? sender, object e) => TrackCursor();

        /// <summary>Starts the drag once the cursor leaves the drag threshold, then moves the pill with it.</summary>
        private void TrackCursor()
        {
            if (!_isPressed || !Native.GetCursorPos(out var cursor)) return;

            if (!_isDragging)
            {
                if (_mode == PillMode.Fixed) return; // fixed next to the tray: a press is only a click
                uint dpi = Native.GetDpiForWindow(_hwnd);
                if (Math.Abs(cursor.X - _pressCursor.X) < Native.GetSystemMetricsForDpi(Native.SM_CXDRAG, dpi)
                    && Math.Abs(cursor.Y - _pressCursor.Y) < Native.GetSystemMetricsForDpi(Native.SM_CYDRAG, dpi))
                    return;
                _isDragging = true;
                Root.Cursor = _dragCursor ??= InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
                // Fresh taskbars and buttons for the whole drag (any taskbar can be the target).
                _taskbars = Taskbars.FindAll();
                RefreshOccupancy(all: true);
            }

            MoveWithCursor(cursor);
        }

        /// <summary>
        /// Puts the pill on the taskbar under the cursor (or on the cursor's monitor), at the nearest free
        /// spot to where the cursor holds it. Where there is no room, the pill stays where it is.
        /// </summary>
        private void MoveWithCursor(Native.POINT cursor)
        {
            if (Taskbars.At(_taskbars, cursor) is not { IsVisible: true } taskbar) return;
            var size = PixelSize(taskbar);
            int desired = cursor.X - (int)Math.Round(_grabFraction * size.Width);
            if (FitLeft(taskbar, desired, size.Width) is not int left) return;

            var bounds = BoundsOn(taskbar, left, size);
            _dragTaskbar = taskbar;
            _lastBounds = bounds;
            // Compared with the real window: moving onto a monitor with another DPI makes the system
            // rescale the window, which the next frame has to undo.
            if (!IsWindowAt(bounds))
                Native.SetWindowPos(_hwnd, 0, bounds.X, bounds.Y, bounds.Width, bounds.Height, SWP_MOVE_AND_SIZE);
        }

        private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (!_isPressed) return;
            TrackCursor(); // the release position counts, even if the last moves were dropped
            bool wasDrag = _isDragging;
            EndPress(save: wasDrag);
            Root.ReleasePointerCapture(e.Pointer);
            e.Handled = true;
            if (!wasDrag && Native.GetWindowRect(_hwnd, out var window))
                _onSegmentClick(new RectInt32(window.Left, window.Top, window.Width, window.Height));
        }

        /// <summary>Ends a press or drag (also when the capture is lost) and saves a dragged position.</summary>
        private void EndPress(bool save)
        {
            if (!_isPressed) return;
            CompositionTarget.Rendering -= OnPressFrame;
            _isPressed = false;
            _isDragging = false;
            Root.Cursor = null;
            ShowToolTips(true);
            if (save) SaveDraggedPosition();
            UpdatePlacement();
        }

        private void SaveDraggedPosition()
        {
            if (_dragTaskbar is not { } taskbar) return;
            var b = taskbar.Bounds;
            string monitorId = Taskbars.StableMonitorId(taskbar);
            _position = TaskbarPillPosition.FromWindowLeft(_lastBounds.X, _lastBounds.Width, b.Left, b.Right, taskbar.Scale, monitorId);
            _settings.PillPosition = _position;
            _settings.PillMonitorId = monitorId; // the monitor dropdown follows the drag
        }

        /// <summary>Takes the segment tooltips off (closing an open one) or puts them back (text in Tag).</summary>
        private void ShowToolTips(bool show)
        {
            foreach (var cell in _segments.Select(s => s.Cell).Where(c => c.Tag is string))
                ToolTipService.SetToolTip(cell, show ? cell.Tag : null);
        }
    }
}
