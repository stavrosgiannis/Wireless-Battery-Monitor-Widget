using System.Diagnostics;
using Windows.ApplicationModel;

namespace Wireless_Battery_Monitor_Widget.Services;

/// <summary>
/// "Start with Windows" via the MSIX startup task declared in Package.appxmanifest.
/// The user stays in control: once they disable it in Settings, only they can turn it back on there.
/// </summary>
public static class AutostartService
{
    private const string TaskId = "WirelessBatteryMonitorStartup";

    public static async Task<StartupTaskState?> GetStateAsync()
    {
        try
        {
            return (await StartupTask.GetAsync(TaskId)).State;
        }
        catch (Exception ex)
        {
            // No package identity (unpackaged run) or task not declared.
            Debug.WriteLine($"[Autostart] {ex.Message}");
            return null;
        }
    }

    public static bool IsOn(StartupTaskState? state) =>
        state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;

    /// <summary>Turns autostart on or off and returns the resulting state.</summary>
    public static async Task<StartupTaskState?> SetAsync(bool enable)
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
            Debug.WriteLine($"[Autostart] {ex.Message}");
            return null;
        }
    }
}
