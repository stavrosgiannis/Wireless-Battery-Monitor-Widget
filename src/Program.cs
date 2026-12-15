using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Wireless_Battery_Monitor_Widget.Services;
using Wireless_Battery_Monitor_Widget.Services.Updates;

namespace Wireless_Battery_Monitor_Widget;

/// <summary>
/// Custom entry point (DISABLE_XAML_GENERATED_MAIN) so that only one instance runs; see
/// <see cref="SingleInstance"/>. Started as the update helper (<see cref="UpdateHelper"/>), it only
/// replaces the files of the portable app and ends, without any window.
/// </summary>
public static class Program
{
    [STAThread]
    private static int Main()
    {
        App.LogUnhandledExceptions();
        if (UpdateHelper.TryRun(Environment.GetCommandLineArgs(), out int helperExitCode)) return helperExitCode;

        WinRT.ComWrappersSupport.InitializeComWrappers();
        if (SingleInstance.RedirectIfAlreadyRunning()) return 0;

        Application.Start(_ignored =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });
        return 0;
    }
}
