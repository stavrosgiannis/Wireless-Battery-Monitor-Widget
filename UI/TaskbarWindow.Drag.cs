using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Wireless_Battery_Monitor_Widget.Interop;

namespace Wireless_Battery_Monitor_Widget.UI
{
    /// <summary>
    /// Click vs. drag on the pill. A press that moves less than the system drag threshold is a click
    /// (opens the flyout); beyond it, the window follows the mouse horizontally inside the taskbar and
    /// the new place is saved on release. Positions are taken from the screen cursor in physical
    /// pixels, because the window moves under the pointer while dragging. Pointer moves alone are not
    /// enough: with the window moving under the pointer, some are dropped, so while the button is held
    /// the cursor is also checked once per rendered frame.
    /// </summary>
    public sealed partial class TaskbarWindow
    {
        private const uint SWP_MOVE_ONLY =
            Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER;

        private bool _isPressed;  // left button down on the pill; placement is suspended
        private bool _isDragging; // moved beyond the drag threshold since the press
        private Native.POINT _pressCursor;
        private int _pressWindowLeft;
        private InputCursor? _dragCursor;

        private void InitializeDrag()
        {
            Root.PointerPressed += OnPointerPressed;
            Root.PointerMoved += OnPointerMoved;
            Root.PointerReleased += OnPointerReleased;
            Root.PointerCaptureLost += (_, _) => EndPress(save: _isDragging);
            Root.PointerCanceled += (_, _) => EndPress(save: _isDragging);
        }

        private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (_isPressed || !e.GetCurrentPoint(Root).Properties.IsLeftButtonPressed) return;
            if (!Native.GetCursorPos(out _pressCursor) || !Native.GetWindowRect(_hwnd, out var window)) return;

            _pressWindowLeft = window.Left;
            _isPressed = true;
            _isDragging = false;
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

        /// <summary>Starts the drag once the cursor leaves the drag threshold, then moves the window with it.</summary>
        private void TrackCursor()
        {
            if (!_isPressed || !Native.GetCursorPos(out var cursor)) return;

            if (!_isDragging)
            {
                uint dpi = Native.GetDpiForWindow(_hwnd);
                if (Math.Abs(cursor.X - _pressCursor.X) < Native.GetSystemMetricsForDpi(Native.SM_CXDRAG, dpi)
                    && Math.Abs(cursor.Y - _pressCursor.Y) < Native.GetSystemMetricsForDpi(Native.SM_CYDRAG, dpi))
                    return;
                _isDragging = true;
                Root.Cursor = _dragCursor ??= InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
            }

            MoveWindowTo(_pressWindowLeft + cursor.X - _pressCursor.X);
        }

        private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (!_isPressed) return;
            TrackCursor(); // the release position counts, even if the last moves were dropped
            bool wasDrag = _isDragging;
            EndPress(save: wasDrag);
            Root.ReleasePointerCapture(e.Pointer);
            e.Handled = true;
            if (!wasDrag) _onSegmentClick();
        }

        /// <summary>Ends a press or drag (also when the capture is lost) and saves a dragged position.</summary>
        private void EndPress(bool save)
        {
            if (!_isPressed) return;
            CompositionTarget.Rendering -= OnPressFrame;
            _isPressed = false;
            _isDragging = false;
            Root.Cursor = null;
            if (save) SaveCurrentPosition();
            UpdatePlacement();
        }

        /// <summary>Moves the window horizontally, kept completely inside the taskbar.</summary>
        private void MoveWindowTo(int left)
        {
            nint taskbar = Native.FindWindow("Shell_TrayWnd", null);
            if (!TryGetVisibleTaskbar(taskbar, out var tb) || !Native.GetWindowRect(_hwnd, out var window)) return;

            left = TaskbarPillPosition.ClampLeft(left, tb.Left, tb.Right, window.Width);
            if (left == window.Left) return;
            Native.SetWindowPos(_hwnd, 0, left, window.Top, 0, 0, SWP_MOVE_ONLY);
            _lastBounds = new RectInt32(left, window.Top, window.Width, window.Height);
        }

        private void SaveCurrentPosition()
        {
            nint taskbar = Native.FindWindow("Shell_TrayWnd", null);
            if (!TryGetVisibleTaskbar(taskbar, out var tb) || !Native.GetWindowRect(_hwnd, out var window)) return;

            double scale = Native.GetDpiForWindow(taskbar) / 96.0;
            _position = TaskbarPillPosition.FromWindowLeft(window.Left, window.Width, tb.Left, tb.Right, scale);
            _positionSettings.Save(_position);
        }
    }
}
