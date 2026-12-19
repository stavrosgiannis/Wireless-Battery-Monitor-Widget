using System.Runtime.InteropServices;

namespace Wireless_Battery_Monitor_Widget.Interop;

internal static partial class Native
{
    public const int GWL_EXSTYLE = -20;
    public const long WS_EX_TOOLWINDOW = 0x00000080;
    public const long WS_EX_NOACTIVATE = 0x08000000;
    public const long WS_EX_APPWINDOW = 0x00040000;

    public static readonly nint HWND_TOPMOST = -1;
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_FRAMECHANGED = 0x0020;
    public const uint SWP_NOOWNERZORDER = 0x0200;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern nint FindWindow(string? className, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern nint FindWindowEx(nint parent, nint childAfter, string? className, string? windowName);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowRect(nint hWnd, out RECT rect);

    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(nint hWnd);

    public const int SM_CXDRAG = 68;
    public const int SM_CYDRAG = 69;

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X, Y;
    }

    [DllImport("user32.dll")]
    public static extern int GetSystemMetricsForDpi(int index, uint dpi);

    /// <summary>Cursor position in physical screen pixels (the process is per-monitor DPI aware).</summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    private const int VK_CONTROL = 0x11;

    /// <summary>A Ctrl key is held down right now (either one).</summary>
    public static bool IsControlDown() => (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr64(nint hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr64(nint hWnd, int index, nint value);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong32(nint hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong32(nint hWnd, int index, int value);

    public static long GetWindowLong(nint hWnd, int index) =>
        IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, index) : GetWindowLong32(hWnd, index);

    public static void SetWindowLong(nint hWnd, int index, long value)
    {
        if (IntPtr.Size == 8) SetWindowLongPtr64(hWnd, index, (nint)value);
        else SetWindowLong32(hWnd, index, (int)value);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindowVisible(nint hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetForegroundWindow(nint hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(nint hWnd, int command);

    private const int SW_SHOWNOACTIVATE = 4;

    /// <summary>
    /// Un-minimizes a window without activating it. Our windows have no minimize button, but other
    /// tools (or "minimize all") can still minimize them. Returns true if it was minimized.
    /// </summary>
    public static bool RestoreIfMinimized(nint hWnd)
    {
        if (!IsIconic(hWnd)) return false;
        ShowWindow(hWnd, SW_SHOWNOACTIVATE);
        return true;
    }

    // QUERY_USER_NOTIFICATION_STATE
    private const int QUNS_BUSY = 2;                    // a full-screen app is in the foreground
    private const int QUNS_RUNNING_D3D_FULL_SCREEN = 3; // exclusive full-screen game
    private const int QUNS_PRESENTATION_MODE = 4;       // presentation settings / slide show

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hWnd, System.Text.StringBuilder name, int maxCount);

    /// <summary>
    /// True while a full-screen app, game or presentation covers the taskbar's monitor.
    /// The notification state is system-wide and only judged for the primary monitor: it is also
    /// reported for transparent full-screen overlays (e.g. game overlay tools) and for full-screen
    /// windows on another monitor, and not for full-screen windows on a secondary monitor. So the
    /// foreground window must really cover the taskbar's monitor; on the primary monitor the shell must
    /// agree as well. The presentation mode applies to every monitor.
    /// </summary>
    public static bool IsFullScreenAppActive(nint taskbar)
    {
        if (SHQueryUserNotificationState(out int state) != 0) return false;
        if (state == QUNS_PRESENTATION_MODE) return true;

        nint monitor = MonitorFromWindow(taskbar);
        if (!TryGetMonitorInfo(monitor, out var info)) return false;
        if (info.IsPrimary && state is not (QUNS_BUSY or QUNS_RUNNING_D3D_FULL_SCREEN)) return false;

        nint foreground = GetForegroundWindow();
        if (foreground == 0 || IsDesktopWindow(foreground) || MonitorFromWindow(foreground) != monitor) return false;
        if (!GetWindowRect(foreground, out var window)) return false;
        bool coversMonitor = window.Left <= info.Bounds.Left && window.Top <= info.Bounds.Top
            && window.Right >= info.Bounds.Right && window.Bottom >= info.Bounds.Bottom;
        // Start, Search and the Widgets board are screen-sized foreground windows as well, but the taskbar
        // stays in front of them; a full-screen app covers it.
        return coversMonitor && !IsTaskbarInFront(taskbar);
    }

    private const uint GA_ROOT = 2;

    [DllImport("user32.dll")]
    private static extern nint WindowFromPoint(POINT point);

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint hWnd, uint flags);

    /// <summary>
    /// True when a click at one of a few points along the taskbar (an eighth from each end, the middle) would
    /// land on the taskbar itself, so nothing covers it there. Hit testing skips hidden and click-through
    /// windows. A hit on the pill doesn't count.
    /// </summary>
    private static bool IsTaskbarInFront(nint taskbar)
    {
        if (!GetWindowRect(taskbar, out var bar) || bar.Width <= 0 || bar.Height <= 0) return false;
        bool horizontal = bar.Width >= bar.Height;
        foreach (int eighths in (ReadOnlySpan<int>)[1, 4, 7])
        {
            var point = horizontal
                ? new POINT { X = bar.Left + bar.Width * eighths / 8, Y = bar.Top + bar.Height / 2 }
                : new POINT { X = bar.Left + bar.Width / 2, Y = bar.Top + bar.Height * eighths / 8 };
            nint hit = WindowFromPoint(point);
            if (hit != 0 && GetAncestor(hit, GA_ROOT) == taskbar) return true;
        }
        return false;
    }

    private const int GWLP_HWNDPARENT = -8;

    /// <summary>
    /// Makes <paramref name="owner"/> (0: none) the owner of the top-level window <paramref name="hWnd"/>:
    /// an owned window always stays above its owner, also when the owner changes z-order band.
    /// </summary>
    public static void SetOwner(nint hWnd, nint owner) => SetWindowLong(hWnd, GWLP_HWNDPARENT, owner);

    private const uint ZBID_DESKTOP = 1; // the z-order band of every ordinary window
    private static bool s_hasWindowBand = true;

    // Undocumented, exported by user32 since Windows 8; reading another process's band needs no rights.
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowBand(nint hWnd, out uint band);

    /// <summary>
    /// True while the window is in a z-order band above the desktop's, where no ordinary window can get
    /// above it: Explorer lifts the taskbar there while Start or Search is open. False for a window that
    /// is gone, and when Windows can't tell.
    /// </summary>
    public static bool IsAboveDesktopBand(nint hWnd)
    {
        if (!s_hasWindowBand || hWnd == 0) return false;
        try
        {
            return GetWindowBand(hWnd, out uint band) && band > ZBID_DESKTOP;
        }
        catch (EntryPointNotFoundException)
        {
            s_hasWindowBand = false;
            return false;
        }
    }

    private static bool IsDesktopWindow(nint hWnd)
    {
        var name = new System.Text.StringBuilder(32);
        GetClassName(hWnd, name, name.Capacity);
        return name.ToString() is "Progman" or "WorkerW";
    }

    private const uint WM_NCCALCSIZE = 0x0083;

    private const nuint OverlaySubclassId = 1;

    private delegate nint SubclassProc(nint hWnd, uint msg, nint wParam, nint lParam, nuint id, nuint refData);

    // Static so the delegate outlives every window it is installed on.
    // The client area covers the whole window, so no frame is drawn.
    private static readonly SubclassProc OverlayProc = (hWnd, msg, wParam, lParam, _, _) =>
        msg == WM_NCCALCSIZE && wParam != 0 ? 0 : DefSubclassProc(hWnd, msg, wParam, lParam);

    [DllImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowSubclass(nint hWnd, SubclassProc proc, nuint id, nuint refData);

    [DllImport("comctl32.dll")]
    private static extern nint DefSubclassProc(nint hWnd, uint msg, nint wParam, nint lParam);

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWCP_ROUND = 2;
    private const uint DWMWA_COLOR_NONE = 0xFFFFFFFE;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hWnd, int attribute, ref uint value, int size);

    /// <summary>
    /// No taskbar button, no Alt+Tab entry, never takes focus when clicked, and no Windows 11
    /// window border or rounded corners (the content draws its own pill).
    /// </summary>
    public static void MakeOverlayWindow(nint hWnd)
    {
        MakeFrameless(hWnd, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

        uint borderColor = DWMWA_COLOR_NONE;
        DwmSetWindowAttribute(hWnd, DWMWA_BORDER_COLOR, ref borderColor, sizeof(uint));
        uint corners = DWMWCP_DONOTROUND;
        DwmSetWindowAttribute(hWnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corners, sizeof(uint));
    }

    /// <summary>
    /// Like the Windows 11 tray flyouts: no taskbar button, no Alt+Tab entry, no frame, but it can be
    /// activated (for Esc and losing focus) and keeps the system's rounded corners, border and shadow.
    /// </summary>
    public static void MakeFlyoutWindow(nint hWnd)
    {
        MakeFrameless(hWnd, WS_EX_TOOLWINDOW);
        uint corners = DWMWCP_ROUND;
        DwmSetWindowAttribute(hWnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corners, sizeof(uint));
    }

    private static void MakeFrameless(nint hWnd, long addedExStyle)
    {
        long ex = GetWindowLong(hWnd, GWL_EXSTYLE);
        ex = (ex | addedExStyle) & ~WS_EX_APPWINDOW;
        SetWindowLong(hWnd, GWL_EXSTYLE, ex);

        // The overlapped presenter insists on WS_DLGFRAME even without border and title bar and
        // paints it as a light frame; OverlayProc removes the non-client area.
        SetWindowSubclass(hWnd, OverlayProc, OverlaySubclassId, 0);
        SetWindowPos(hWnd, 0, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }
}
