using Windows.ApplicationModel;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Services.Autostart;

/// <summary>Autostart via the MSIX startup task declared in Package.appxmanifest (packaged app).</summary>
public sealed class StartupTaskAutostart : IAutostartService
{
    private const string TaskId = "WirelessBatteryMonitorStartup";

    public async Task<StartupTaskState?> GetStateAsync()
    {
        try
        {
            return (await StartupTask.GetAsync(TaskId)).State;
        }
        catch (Exception ex)
        {
            // Task not declared in the manifest.
            AppLog.Warn("Autostart", $"{ex.Message}");
            return null;
        }
    }

    public async Task<StartupTaskState?> SetAsync(bool enable)
    {
        try
        {
            var task = await StartupTask.GetAsync(TaskId);
            if (enable && task.State == StartupTaskState.Disabled) return await task.RequestEnableAsync();
            if (!enable && task.State == StartupTaskState.Enabled) task.Disable();
            return task.State;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Autostart", $"{ex.Message}");
            return null;
        }
    }
}
