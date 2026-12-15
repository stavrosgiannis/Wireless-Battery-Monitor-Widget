using System.Runtime.InteropServices;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Interop;

/// <summary>
/// Reports when the PC resumes from sleep / hibernation or the user unlocks the session, the moments when
/// device states may have changed unseen. Resume comes from PowerRegisterSuspendResumeNotification (a
/// callback on a system thread, no window needed); unlock from WTSRegisterSessionNotification on a hidden
/// message-only window, so create this on the UI thread, whose message loop dispatches it.
/// The same window also tracks whether anyone can see the screen (<see cref="Activity"/>): the session
/// locked or unlocked (WM_WTSSESSION_CHANGE) and the display turned off or on (GUID_CONSOLE_DISPLAY_STATE
/// via RegisterPowerSettingNotification, WM_POWERBROADCAST). The pill pauses its timers meanwhile.
/// </summary>
internal sealed class SystemResumeWatcher : IDisposable
{
    private const string WindowClassName = "WirelessBatteryMonitor.ResumeWatcher";
    private const uint DEVICE_NOTIFY_CALLBACK = 2;
    private const uint PBT_APMRESUMEAUTOMATIC = 0x0012;
    private const uint WM_WTSSESSION_CHANGE = 0x02B1;
    private const int WTS_SESSION_LOCK = 0x7;
    private const int WTS_SESSION_UNLOCK = 0x8;
    private const uint WM_POWERBROADCAST = 0x0218;
    private const int PBT_POWERSETTINGCHANGE = 0x8013;
    private const uint DEVICE_NOTIFY_WINDOW_HANDLE = 0;
    private const uint DisplayOff = 0; // GUID_CONSOLE_DISPLAY_STATE data: 0 off, 1 on, 2 dimmed (still visible)

    /// <summary>The console display turned on, off or dimmed.</summary>
    private static readonly Guid GUID_CONSOLE_DISPLAY_STATE = new("6FE69556-704A-47A0-8F24-C28D936FDA47");
    private const uint NOTIFY_FOR_THIS_SESSION = 0;
    private static readonly nint HWND_MESSAGE = -3;

    private readonly Action<string> _onResumed;
    private readonly PowerCallback _powerCallback; // keep the delegates alive while registered
    private readonly WndProc _wndProc;
    private readonly nint _subscribeParameters;
    private readonly nint _powerRegistration;
    private readonly nint _window;
    private readonly nint _displayRegistration;
    private bool _disposed;

    /// <summary>
    /// Whether the session is locked and whether the display is off. Starts as unlocked and on (the app
    /// starts in a signed-in session; the system reports the display state right after registering).
    /// </summary>
    public SystemActivity Activity { get; private set; }

    /// <summary>Raised on the UI thread when <see cref="Activity"/> changed.</summary>
    public event EventHandler<SystemActivity>? ActivityChanged;

    /// <param name="onResumed">Called with "resume" or "unlock", on a system thread or the UI thread.</param>
    public SystemResumeWatcher(Action<string> onResumed)
    {
        _onResumed = onResumed;
        _powerCallback = OnPowerEvent;
        _wndProc = WindowProc;

        _subscribeParameters = Marshal.AllocHGlobal(2 * nint.Size);
        Marshal.WriteIntPtr(_subscribeParameters, Marshal.GetFunctionPointerForDelegate(_powerCallback));
        Marshal.WriteIntPtr(_subscribeParameters, nint.Size, 0);
        if (PowerRegisterSuspendResumeNotification(DEVICE_NOTIFY_CALLBACK, _subscribeParameters, out _powerRegistration) != 0)
            AppLog.Warn("Resume", "Suspend/resume notification unavailable");

        var wc = new WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = GetModuleHandle(null),
            lpszClassName = WindowClassName,
        };
        RegisterClassEx(ref wc); // fails harmlessly if already registered
        _window = CreateWindowEx(0, WindowClassName, WindowClassName, 0, 0, 0, 0, 0, HWND_MESSAGE, 0, wc.hInstance, 0);
        if (_window == 0 || !WTSRegisterSessionNotification(_window, NOTIFY_FOR_THIS_SESSION))
            AppLog.Warn("Resume", "Session unlock notification unavailable");
        // Without it the display simply counts as always on.
        if (_window != 0)
            _displayRegistration = RegisterPowerSettingNotification(_window, GUID_CONSOLE_DISPLAY_STATE, DEVICE_NOTIFY_WINDOW_HANDLE);
    }

    private uint OnPowerEvent(nint context, uint type, nint setting)
    {
        // Sent on every resume (a wake by the user also sends PBT_APMRESUMESUSPEND; one is enough).
        if (type is PBT_APMRESUMEAUTOMATIC) Raise("resume");
        return 0;
    }

    private nint WindowProc(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == WM_WTSSESSION_CHANGE)
        {
            if (wParam == WTS_SESSION_LOCK) SetActivity(Activity with { IsSessionLocked = true });
            else if (wParam == WTS_SESSION_UNLOCK)
            {
                SetActivity(Activity with { IsSessionLocked = false });
                Raise("unlock");
            }
        }
        else if (msg == WM_POWERBROADCAST && wParam == PBT_POWERSETTINGCHANGE && lParam != 0)
        {
            // lParam: POWERBROADCAST_SETTING { GUID PowerSetting; DWORD DataLength; UCHAR Data[]; }
            var setting = Marshal.PtrToStructure<Guid>(lParam);
            int length = Marshal.ReadInt32(lParam, 16);
            if (setting == GUID_CONSOLE_DISPLAY_STATE && length >= sizeof(uint))
                SetActivity(Activity with { IsDisplayOff = (uint)Marshal.ReadInt32(lParam, 20) == DisplayOff });
            return 1; // TRUE: the notification was handled
        }
        return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private void SetActivity(SystemActivity activity)
    {
        if (_disposed || activity == Activity) return;
        Activity = activity;
        AppLog.Info("Resume", $"Session locked: {activity.IsSessionLocked}, display off: {activity.IsDisplayOff}");
        // Exceptions must not escape into native code: that would end the process.
        try
        {
            ActivityChanged?.Invoke(this, activity);
        }
        catch (Exception ex)
        {
            AppLog.Error("Resume", $"{ex}");
        }
    }

    private void Raise(string reason)
    {
        if (_disposed) return;
        // Exceptions must not escape into native code: that would end the process.
        try
        {
            _onResumed(reason);
        }
        catch (Exception ex)
        {
            AppLog.Error("Resume", $"{ex}");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_powerRegistration != 0) PowerUnregisterSuspendResumeNotification(_powerRegistration);
        Marshal.FreeHGlobal(_subscribeParameters);
        if (_displayRegistration != 0) UnregisterPowerSettingNotification(_displayRegistration);
        if (_window != 0)
        {
            WTSUnRegisterSessionNotification(_window);
            DestroyWindow(_window);
        }
    }

    private delegate uint PowerCallback(nint context, uint type, nint setting);

    private delegate nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam);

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

    [DllImport("powrprof.dll")]
    private static extern uint PowerRegisterSuspendResumeNotification(uint flags, nint recipient, out nint registrationHandle);

    [DllImport("powrprof.dll")]
    private static extern uint PowerUnregisterSuspendResumeNotification(nint registrationHandle);

    [DllImport("wtsapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSRegisterSessionNotification(nint hWnd, uint flags);

    [DllImport("wtsapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSUnRegisterSessionNotification(nint hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint RegisterPowerSettingNotification(nint recipient, in Guid powerSettingGuid, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterPowerSettingNotification(nint handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowEx(uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint hWnd);

    [DllImport("user32.dll")]
    private static extern nint DefWindowProc(nint hWnd, uint msg, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? moduleName);
}
