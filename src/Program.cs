using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Wireless_Battery_Monitor_Widget.Services;

namespace Wireless_Battery_Monitor_Widget;

/// <summary>
/// Custom entry point (DISABLE_XAML_GENERATED_MAIN) so that only one instance runs; see
/// <see cref="SingleInstance"/>.
/// </summary>
public static class Program
{
    [STAThread]
    private static int Main()
    {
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
