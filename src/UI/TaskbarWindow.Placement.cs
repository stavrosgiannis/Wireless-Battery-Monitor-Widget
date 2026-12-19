using Windows.Foundation;
using Windows.Graphics;
using Wireless_Battery_Monitor_Widget.Interop;
using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.UI
{
    /// <summary>
    /// Where the pill goes. Every taskbar counts (primary and secondary monitors). With a saved position the
    /// pill sits on its monitor's taskbar (the primary one if that monitor is gone) at the saved distance
    /// from the anchored edge; without one, left of the tray on the primary taskbar. In both cases it is
    /// moved to the nearest gap between the shell's own buttons (<see cref="TaskbarOccupancy"/>), without
    /// changing what is saved, so it returns once room is free again; if its taskbar has no gap wide
    /// enough, it goes to the default place. The default place is on the monitor chosen in the settings
    /// (the primary one if none or gone); in fixed mode the pill is always there.
    /// Sized for the DPI of the taskbar's monitor.
    /// </summary>
    public sealed partial class TaskbarWindow
    {
        private const double GapToShellButtons = 4;   // DIPs kept free next to the taskbar's own buttons
        private const double FallbackTrayWidth = 300; // DIPs, used if the tray area can't be found
        private const int OccupancyRefreshTicks = 13; // placement ticks (~10 s) between button re-scans
        private static readonly TimeSpan OccupancySettleDelay = TimeSpan.FromMilliseconds(600);
        private const int OccupancySettleScans = 2;   // after a foreground change: at 0.6 s and 1.2 s

        private List<Taskbar> _taskbars = [];
        private string _taskbarsSignature = "";
        private Taskbar? _pillTaskbar; // the taskbar the pill was last placed on
        private nint _owner;           // the taskbar that owns the pill's window (UpdateOwner); 0: none
        private Size _pillSizeDip;
        private int _ticksSinceOccupancyRefresh;
        private int _settleScansLeft;

        /// <param name="HasNoRoom">No free gap was wide enough: the pill overlaps the taskbar's buttons.</param>
        private readonly record struct Placement(Taskbar Taskbar, RectInt32 Bounds, bool HasNoRoom);

        private void UpdatePlacement()
        {
            // While the pill is held or dragged, the drag owns the window position.
            if (_isClosed || _isPressed) return;

            _taskbars = Taskbars.FindAll();
            NoticeTaskbarChanges();

            if (!_hasContent || !TryMeasurePill() || ResolveArrangedPlacement() is not { } placement
                || Native.IsFullScreenAppActive(placement.Taskbar.Hwnd))
            {
                SetVisible(false);
                return;
            }

            _pillTaskbar = placement.Taskbar;
            UpdateOwner(_alwaysOnTop ? placement.Taskbar.Hwnd : 0);
            ReportRoom(placement.HasNoRoom);
            Native.RestoreIfMinimized(_hwnd);
            // Compared with the real window, which the system rescales when it lands on another DPI.
            if (!IsWindowAt(placement.Bounds)) AppWindow.MoveAndResize(placement.Bounds);
            _lastBounds = placement.Bounds;

            SetVisible(!_isHoverHidden);
            if (_alwaysOnTop)
                Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }

        /// <summary>
        /// Lets the taskbar the pill sits on own the pill's window (0: no owner), so the pill stays above it
        /// while Explorer lifts it above every ordinary window (Start or Search open; <see cref="PillOwner"/>).
        /// A drag keeps the owner until the pill is placed again.
        /// </summary>
        private void UpdateOwner(nint taskbar)
        {
            if (PillOwner.Next(_owner, taskbar, Native.IsAboveDesktopBand) is not { } owner) return;
            Native.SetOwner(_hwnd, owner);
            _owner = owner;
        }

        /// <summary>
        /// With several candidate arrangements (automatic content or layout), the first, widest one for
        /// which a free gap is wide enough; else the most compact. Switches the pill to it if needed.
        /// </summary>
        private Placement? ResolveArrangedPlacement()
        {
            if (_candidates.Count <= 1) return ResolvePlacement();
            var pick = _candidates[^1];
            foreach (var candidate in _candidates)
            {
                _pillSizeDip = new Size(CandidateWidth(candidate), _pillSizeDip.Height);
                if (ResolvePlacement() is not { } placement) return null; // no taskbar to be on
                if (placement.HasNoRoom) continue;
                pick = candidate;
                break;
            }
            if (pick != _applied) ShowArrangement(pick, animate: false);
            return TryMeasurePill() ? ResolvePlacement() : null;
        }

        private Placement? ResolvePlacement()
        {
            Taskbar? fallback = DefaultTaskbar();
            if (EffectivePosition is { } position)
            {
                Taskbar? taskbar = SavedTaskbar(position) ?? fallback;
                if (taskbar is null || !taskbar.IsVisible) return null; // hidden (auto-hide): the pill too
                var size = PixelSize(taskbar);
                int desired = position.ToWindowLeft(taskbar.Bounds.Left, taskbar.Bounds.Right, size.Width, taskbar.Scale);
                if (FitLeft(taskbar, desired, size.Width) is int left)
                    return new Placement(taskbar, BoundsOn(taskbar, left, size), HasNoRoom: false);
                // No gap wide enough on that taskbar: the default place.
            }

            if (fallback is not { IsVisible: true }) return null;
            var defaultSize = PixelSize(fallback);
            int defaultLeft = DefaultLeft(fallback, defaultSize.Width);
            int? fitted = FitLeft(fallback, defaultLeft, defaultSize.Width);
            return new Placement(fallback, BoundsOn(fallback, fitted ?? defaultLeft, defaultSize), HasNoRoom: fitted is null);
        }

        /// <summary>The taskbar of the default place: the chosen monitor's, else the primary one.</summary>
        private Taskbar? DefaultTaskbar() =>
            (_monitorId is { } id ? Taskbars.OnMonitor(_taskbars, id) : null)
            ?? _taskbars.FirstOrDefault(t => t.IsPrimary) ?? _taskbars.FirstOrDefault();

        private Taskbar? SavedTaskbar(TaskbarPillPosition position) =>
            position.MonitorId is { } id ? Taskbars.OnMonitor(_taskbars, id) : null;

        /// <summary>The pill's natural size in DIPs (it changes with its content).</summary>
        private bool TryMeasurePill()
        {
            Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            _pillSizeDip = new Size(Root.DesiredSize.Width, SegmentHeight + 4);
            return _pillSizeDip.Width > 0;
        }

        private SizeInt32 PixelSize(Taskbar taskbar) => new(
            (int)Math.Ceiling(_pillSizeDip.Width * taskbar.Scale),
            (int)Math.Ceiling(_pillSizeDip.Height * taskbar.Scale));

        private bool IsWindowAt(RectInt32 bounds) =>
            Native.GetWindowRect(_hwnd, out var window) && window.Left == bounds.X && window.Top == bounds.Y
            && window.Width == bounds.Width && window.Height == bounds.Height;

        private static RectInt32 BoundsOn(Taskbar taskbar, int left, SizeInt32 size) => new(
            left, taskbar.Bounds.Top + (taskbar.Bounds.Height - size.Height) / 2, size.Width, size.Height);

        /// <summary>
        /// The left edge nearest to <paramref name="desiredLeft"/> where the pill lies in a free gap of the
        /// taskbar; null if no gap is wide enough. Until the buttons are known (or without UI Automation)
        /// the pill is only kept inside the taskbar.
        /// </summary>
        private int? FitLeft(Taskbar taskbar, int desiredLeft, int width)
        {
            var b = taskbar.Bounds;
            if (_occupancy.Get(taskbar.Hwnd) is not { } occupied)
                return TaskbarPillPosition.ClampLeft(desiredLeft, b.Left, b.Right, width);
            int margin = (int)Math.Round(GapToShellButtons * taskbar.Scale);
            return TaskbarFreeSpace.NearestLeft(desiredLeft, width, TaskbarFreeSpace.Free(b.Left, b.Right, occupied, margin));
        }

        /// <summary>Just left of the notification area (tray icons, clock); on a secondary taskbar, of its clock.</summary>
        private int DefaultLeft(Taskbar taskbar, int width)
        {
            int trayLeft;
            nint tray = taskbar.IsPrimary ? Native.FindWindowEx(taskbar.Hwnd, 0, "TrayNotifyWnd", null) : 0;
            if (tray != 0 && Native.GetWindowRect(tray, out var trayRect) && trayRect.Width > 0)
                trayLeft = trayRect.Left;
            else if (_occupancy.Get(taskbar.Hwnd) is { Count: > 0 } occupied)
                trayLeft = occupied[^1].Left;
            else
                trayLeft = taskbar.Bounds.Right - (int)(FallbackTrayWidth * taskbar.Scale);
            return trayLeft - width - (int)Math.Round(GapToShellButtons * taskbar.Scale);
        }

        /// <summary>Taskbars added, removed, moved or resized (displays, DPI, Explorer restart): re-scan all.</summary>
        private void NoticeTaskbarChanges()
        {
            string signature = string.Join(";", _taskbars.Select(t =>
                $"{t.Hwnd}:{t.Bounds.Left},{t.Bounds.Top},{t.Bounds.Right},{t.Bounds.Bottom}:{t.MonitorInfo.DeviceName}:{t.Dpi}:{t.IsVisible}"));
            if (signature == _taskbarsSignature) return;
            _taskbarsSignature = signature;
            Taskbars.ForgetMonitorIds();
            RefreshOccupancy(all: true);
        }

        /// <summary>
        /// Re-scans the taskbar buttons in the background: all taskbars, or only the ones that matter now
        /// (the pill's, the saved one and the primary one). Placement follows when something changed.
        /// </summary>
        private void RefreshOccupancy(bool all = false)
        {
            _ticksSinceOccupancyRefresh = 0;
            if (_isClosed || !_hasContent) return;
            if (_taskbars.Count == 0) _taskbars = Taskbars.FindAll();
            if (all)
            {
                _occupancy.Refresh(_taskbars);
                return;
            }

            var saved = EffectivePosition is { } position ? SavedTaskbar(position) : null;
            var fallback = DefaultTaskbar();
            _occupancy.Refresh(_taskbars.Where(t =>
                t.IsPrimary || t.Hwnd == _pillTaskbar?.Hwnd || t.Hwnd == saved?.Hwnd || t.Hwnd == fallback?.Hwnd));
        }
    }
}
