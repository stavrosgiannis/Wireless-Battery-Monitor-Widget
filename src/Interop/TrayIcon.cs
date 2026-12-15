using System.Diagnostics;
using System.Runtime.InteropServices;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Interop;

/// <summary>One entry of the tray context menu. A null <see cref="Text"/> is a separator.</summary>
internal sealed record TrayMenuItem(string? Text, Action? Invoke = null, bool IsChecked = false, bool IsDefault = false)
{
    public static TrayMenuItem Separator { get; } = new(Text: null);
}

/// <summary>
/// Notification area icon with a native context menu, built on Shell_NotifyIcon. It owns a hidden
/// top-level window (created on the calling UI thread) that receives the icon's callbacks and the
/// "TaskbarCreated" broadcast, so the icon comes back after Explorer restarts.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const string WindowClassName = "WirelessBatteryMonitor.TrayIcon";
    private const uint IconId = 1;
    private const uint WM_NULL = 0x0000;
    private const uint WM_CONTEXTMENU = 0x007B;
    private const uint WM_LBUTTONDBLCLK = 0x0203;
    private const uint WM_USER = 0x0400;
    private const uint WM_APP = 0x8000;
    private const uint WM_TRAYICON = WM_APP + 1;
    private const uint NIN_SELECT = WM_USER;
    private const uint NIN_KEYSELECT = WM_USER + 1;

    private readonly WndProc _wndProc; // keeps the delegate alive while the window exists
    private readonly Func<IReadOnlyList<TrayMenuItem>> _buildMenu;
    private readonly Action _onActivate;
    private readonly uint _taskbarCreatedMessage;
    private readonly nint _window;
    private nint _icon;
    private string _toolTip;
    private bool _disposed;

    /// <param name="iconPath">Path of an .ico file.</param>
    /// <param name="toolTip">Initial tooltip text (max. 127 characters).</param>
    /// <param name="buildMenu">Called on every right click to build the context menu.</param>
    /// <param name="onActivate">Called on left click / double click / keyboard selection.</param>
    public TrayIcon(string iconPath, string toolTip, Func<IReadOnlyList<TrayMenuItem>> buildMenu, Action onActivate)
    {
        _buildMenu = buildMenu;
        _onActivate = onActivate;
        _toolTip = toolTip;
        _wndProc = WindowProc;
        _taskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");

        var wc = new WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = GetModuleHandle(null),
            lpszClassName = WindowClassName,
        };
        RegisterClassEx(ref wc); // fails harmlessly if already registered

        _window = CreateWindowEx(0, WindowClassName, WindowClassName, 0, 0, 0, 0, 0, 0, 0, wc.hInstance, 0);
        if (_window == 0) throw new InvalidOperationException("Could not create the tray icon window.");

        uint dpi = GetDpiForSystem();
        int size = GetSystemMetricsForDpi(SM_CXSMICON, dpi);
        _icon = LoadImage(0, iconPath, IMAGE_ICON, size, size, LR_LOADFROMFILE);

        AddIcon();
    }

    /// <summary>Updates the hover text. Longer texts are truncated by Windows to 127 characters.</summary>
    public void SetToolTip(string text)
    {
        if (_disposed || text == _toolTip) return;
        _toolTip = text;
        var data = CreateData(NIF_TIP | NIF_SHOWTIP);
        Shell_NotifyIcon(NIM_MODIFY, ref data);
    }

    private void AddIcon()
    {
        var data = CreateData(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        Shell_NotifyIcon(NIM_ADD, ref data);
        data.uVersion = NOTIFYICON_VERSION_4;
        Shell_NotifyIcon(NIM_SETVERSION, ref data);
    }

    private NOTIFYICONDATA CreateData(uint flags) => new()
    {
        cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
        hWnd = _window,
        uID = IconId,
        uFlags = flags,
        uCallbackMessage = WM_TRAYICON,
        hIcon = _icon,
        szTip = _toolTip.Length > 127 ? _toolTip[..127] : _toolTip,
    };

    private nint WindowProc(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == WM_TRAYICON)
        {
            // Exceptions must not escape into native code: that would end the process.
            try
            {
                switch ((uint)(lParam & 0xFFFF))
                {
                    case NIN_SELECT or NIN_KEYSELECT or WM_LBUTTONDBLCLK:
                        _onActivate();
                        break;
                    case WM_CONTEXTMENU:
                        ShowContextMenu();
                        break;
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("Tray", $"{ex}");
            }
            return 0;
        }

        if (msg == _taskbarCreatedMessage && _taskbarCreatedMessage != 0)
        {
            AddIcon(); // Explorer was restarted
            return 0;
        }

        return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private void ShowContextMenu()
    {
        var items = _buildMenu();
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
                AppendMenu(menu, MF_STRING | (item.IsChecked ? MF_CHECKED : 0) | (item.Invoke is null ? MF_GRAYED : 0), id, item.Text);
                if (item.IsDefault) SetMenuDefaultItem(menu, id, 0);
            }

            GetCursorPos(out var pt);
            // Required so the menu closes when the user clicks elsewhere.
            SetForegroundWindow(_window);
            uint chosen = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_NONOTIFY | TPM_RIGHTBUTTON | TPM_BOTTOMALIGN,
                pt.X, pt.Y, _window, 0);
            PostMessage(_window, WM_NULL, 0, 0);

            if (chosen > 0 && chosen <= items.Count) items[(int)chosen - 1].Invoke?.Invoke();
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
        var data = CreateData(0);
        Shell_NotifyIcon(NIM_DELETE, ref data);
        DestroyWindow(_window);
        if (_icon != 0) DestroyIcon(_icon);
        _icon = 0;
    }

    #region Win32

    private delegate nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam);

    private const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
    private const uint NIF_MESSAGE = 0x1, NIF_ICON = 0x2, NIF_TIP = 0x4, NIF_SHOWTIP = 0x80;
    private const uint NOTIFYICON_VERSION_4 = 4;
    private const uint MF_STRING = 0x0, MF_GRAYED = 0x1, MF_CHECKED = 0x8, MF_SEPARATOR = 0x800;
    private const uint TPM_RIGHTBUTTON = 0x2, TPM_BOTTOMALIGN = 0x20, TPM_NONOTIFY = 0x80, TPM_RETURNCMD = 0x100;
    private const uint IMAGE_ICON = 1, LR_LOADFROMFILE = 0x10;
    private const int SM_CXSMICON = 49;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int cbSize;
        public nint hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public nint hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public nint hBalloonIcon;
    }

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

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(uint message, ref NOTIFYICONDATA data);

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

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? name);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint LoadImage(nint instance, string name, uint type, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(nint icon);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);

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
