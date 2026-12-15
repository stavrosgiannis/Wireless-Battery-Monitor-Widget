using Windows.ApplicationModel;

namespace Wireless_Battery_Monitor_Widget.Services.Autostart;

/// <summary>
/// "Start with Windows". Packaged: the MSIX startup task (<see cref="StartupTaskAutostart"/>);
/// unpackaged (portable): a value under HKCU\…\Run (<see cref="RegistryAutostart"/>). Both report the
/// state as a <see cref="StartupTaskState"/>; null means autostart is not available.
/// The user stays in control: once they disable it in Windows Settings, only they can turn it back on there.
/// </summary>
public interface IAutostartService
{
    Task<StartupTaskState?> GetStateAsync();

    /// <summary>Turns autostart on or off and returns the resulting state.</summary>
    Task<StartupTaskState?> SetAsync(bool enable);

    static bool IsOn(StartupTaskState? state) =>
        state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
}
