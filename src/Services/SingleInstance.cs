using Microsoft.Windows.AppLifecycle;

namespace Wireless_Battery_Monitor_Widget.Services;

/// <summary>
/// Keeps one running instance: starting the app again, e.g. from the Start menu while it is already
/// running, is redirected to the running instance (which then opens its flyout). That is also the way into
/// the app while the pill is hidden (no device with a battery level), since there is no tray icon.
/// </summary>
internal static class SingleInstance
{
    private const string InstanceKey = "main";

    /// <summary>True when another instance is already running and has received this activation.</summary>
    public static bool RedirectIfAlreadyRunning()
    {
        var mainInstance = AppInstance.FindOrRegisterForKey(InstanceKey);
        if (mainInstance.IsCurrent) return false;

        var args = AppInstance.GetCurrent().GetActivatedEventArgs();
        // Redirect on a worker thread; the STA thread must not block on a WinRT async call itself.
        Task.Run(() => mainInstance.RedirectActivationToAsync(args).AsTask()).Wait();
        return true;
    }

    /// <summary>Raised in the running instance when another start was redirected to it.</summary>
    public static void OnRedirected(Action handler) =>
        AppInstance.GetCurrent().Activated += (_, _) => handler();
}
