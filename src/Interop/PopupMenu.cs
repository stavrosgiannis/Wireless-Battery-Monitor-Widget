using System.Runtime.InteropServices;

namespace Wireless_Battery_Monitor_Widget.Interop;

/// <summary>One entry of a <see cref="PopupMenu"/>. A null <see cref="Text"/> is a separator.</summary>
internal sealed record PopupMenuItem(string? Text, bool IsEnabled = true, bool IsChecked = false, bool IsDefault = false);

/// <summary>
/// A native Win32 context menu (TrackPopupMenuEx), as the tray icon used to show it. It owns a hidden
/// top-level window (created on the calling UI thread) to be the menu's owner: the pill's own window is
/// WS_EX_NOACTIVATE and can't become the foreground window, which the menu needs so a click elsewhere
/// closes it. A native menu, not a XAML MenuFlyout, because a flyout of the small, never-activated pill
/// window would neither fit into it nor close reliably on a click elsewhere.
/// </summary>
internal sealed class PopupMenu : IDisposable
{
    private const string WindowClassName = "WirelessBatteryMonitor.PopupMenu";
    private const uint WM_NULL = 0x0000;

    private readonly WndProc _wndProc; // keeps the delegate alive while the window exists
    private readonly nint _window;
    private bool _disposed;

    public PopupMenu()
    {
        _wndProc = (hWnd, msg, wParam, lParam) => DefWindowProc(hWnd, msg, wParam, lParam);
        var wc = new WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = GetModuleHandle(null),
            lpszClassName = WindowClassName,
        };
        RegisterClassEx(ref wc); // fails harmlessly if already registered

        _window = CreateWindowEx(0, WindowClassName, WindowClassName, 0, 0, 0, 0, 0, 0, 0, wc.hInstance, 0);
        if (_window == 0) throw new InvalidOperationException("Could not create the menu owner window.");
    }

    /// <summary>
    /// Shows the menu at the cursor (above it, like the tray menu was; Windows moves it where there is no
    /// room) and waits until it closes. Returns the index of the chosen item, or null when it was dismissed.
    /// </summary>
    public int? Show(IReadOnlyList<PopupMenuItem> items)
    {
        if (_disposed) return null;
        nint menu = CreatePopupMenu();
        try
        {
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                uint id = (uint)i + 1;
                if (item.Text is null)
                {
                    AppendMenu(menu, MF_SEPARATOR, 0, null);
                    continue;
                }
                AppendMenu(menu, MF_STRING | (item.IsChecked ? MF_CHECKED : 0) | (item.IsEnabled ? 0 : MF_GRAYED), id, item.Text);
                if (item.IsDefault) SetMenuDefaultItem(menu, id, 0);
            }

            GetCursorPos(out var pt);
            // Required so the menu closes when the user clicks elsewhere.
            SetForegroundWindow(_window);
            uint chosen = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_NONOTIFY | TPM_RIGHTBUTTON | TPM_BOTTOMALIGN,
                pt.X, pt.Y, _window, 0);
            PostMessage(_window, WM_NULL, 0, 0);

            return chosen > 0 && chosen <= items.Count ? (int)chosen - 1 : null;
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DestroyWindow(_window);
    }

    #region Win32

    private delegate nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam);

    private const uint MF_STRING = 0x0, MF_GRAYED = 0x1, MF_CHECKED = 0x8, MF_SEPARATOR = 0x800;
    private const uint TPM_RIGHTBUTTON = 0x2, TPM_BOTTOMALIGN = 0x20, TPM_NONOTIFY = 0x80, TPM_RETURNCMD = 0x100;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public int cbSize;
        public uint style;
        public nint lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public nint hInstance;
        public nint hIcon;
        public nint hCursor;
        public nint hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public nint hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X, Y;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowEx(uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint DefWindowProc(nint hWnd, uint msg, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? name);

    [DllImport("user32.dll")]
    private static extern nint CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AppendMenu(nint menu, uint flags, nuint id, string? text);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetMenuDefaultItem(nint menu, uint item, uint byPosition);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint hWnd, nint tpm);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyMenu(nint menu);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(nint hWnd, uint msg, nint wParam, nint lParam);

    #endregion
}
