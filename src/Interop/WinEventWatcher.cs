using System.Runtime.InteropServices;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Interop;

/// <summary>
/// Reports system-wide window events such as foreground changes as they happen.
/// The hooks are out-of-context, so the callback runs on the thread that created the watcher,
/// from its message loop: create it on the UI thread.
/// </summary>
internal sealed class WinEventWatcher : IDisposable
{
    public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;

    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    private delegate void WinEventProc(nint hook, uint eventType, nint hWnd, int idObject, int idChild,
        uint eventThread, uint eventTime);

    private readonly WinEventProc _proc; // keeps the delegate alive while the hooks exist
    private readonly Action<uint> _onEvent;
    private readonly nint[] _hooks;
    private bool _disposed;

    /// <param name="onEvent">Called with the event type, on the creating thread.</param>
    /// <param name="eventTypes">Events to watch; events raised by this process are skipped.</param>
    public WinEventWatcher(Action<uint> onEvent, params uint[] eventTypes)
    {
        _onEvent = onEvent;
        _proc = Callback;
        _hooks = eventTypes
            .Select(type => SetWinEventHook(type, type, 0, _proc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS))
            .Where(hook => hook != 0)
            .ToArray();
    }

    private void Callback(nint hook, uint eventType, nint hWnd, int idObject, int idChild, uint eventThread, uint eventTime)
    {
        if (_disposed) return;
        // Exceptions must not escape into native code: that would end the process.
        try
        {
            _onEvent(eventType);
        }
        catch (Exception ex)
        {
            AppLog.Error("WinEvent", $"{ex}");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var hook in _hooks) UnhookWinEvent(hook);
    }

    [DllImport("user32.dll")]
    private static extern nint SetWinEventHook(uint eventMin, uint eventMax, nint module, WinEventProc proc,
        uint processId, uint threadId, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWinEvent(nint hook);
}
