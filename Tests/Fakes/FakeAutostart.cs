using Windows.ApplicationModel;
using Wireless_Battery_Monitor_Widget.Services.Autostart;

namespace Wireless_Battery_Monitor_Widget.Tests.Fakes;

/// <summary>Autostart whose answers the test chooses.</summary>
internal sealed class FakeAutostart : IAutostartService
{
    public StartupTaskState? State { get; set; } = StartupTaskState.Disabled;

    /// <summary>What Windows does with a request: null follows it, otherwise this state is the answer.</summary>
    public StartupTaskState? ForcedAnswer { get; set; }

    public int SetCount { get; private set; }

    public Task<StartupTaskState?> GetStateAsync() => Task.FromResult(State);

    public Task<StartupTaskState?> SetAsync(bool enable)
    {
        SetCount++;
        State = ForcedAnswer ?? (enable ? StartupTaskState.Enabled : StartupTaskState.Disabled);
        return Task.FromResult(State);
    }
}
