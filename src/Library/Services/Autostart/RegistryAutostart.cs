using Microsoft.Win32;
using Windows.ApplicationModel;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Services.Autostart;

/// <summary>
/// Autostart for the unpackaged (portable) app: a value under HKCU\Software\Microsoft\Windows\CurrentVersion\Run
/// with the quoted path of the running exe. Windows Settings → Apps → Autostart can switch it off; that
/// choice is kept under Explorer\StartupApproved\Run and reported as <see cref="StartupTaskState.DisabledByUser"/>.
/// A value that points to an old location (the folder was moved) is updated when the state is read.
/// </summary>
public sealed class RegistryAutostart : IAutostartService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "WirelessBatteryMonitor";
    // StartupApproved entries: the first byte is even (02) when enabled, odd (03) when the user disabled it.
    private const byte ApprovedDisabledBit = 0x01;

    private readonly string _command;

    public RegistryAutostart() : this(Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, AppDomain.CurrentDomain.FriendlyName + ".exe")) { }

    public RegistryAutostart(string exePath) => _command = $"\"{exePath}\"";

    public Task<StartupTaskState?> GetStateAsync() => Task.FromResult(Read(repairPath: true));

    public Task<StartupTaskState?> SetAsync(bool enable)
    {
        try
        {
            // A switch-off in Windows Settings stays in force: the value is written, but the state read
            // back is DisabledByUser (like the startup task, the app cannot override the user's choice).
            using var run = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (enable) run.SetValue(ValueName, _command, RegistryValueKind.String);
            else run.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            AppLog.Warn("Autostart", $"Writing the Run value failed: {ex.Message}");
        }
        return Task.FromResult(Read(repairPath: false));
    }

    private StartupTaskState? Read(bool repairPath)
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: repairPath);
            if (run?.GetValue(ValueName) is not string command) return StartupTaskState.Disabled;
            if (IsDisabledByUser()) return StartupTaskState.DisabledByUser;

            if (repairPath && !string.Equals(command, _command, StringComparison.OrdinalIgnoreCase))
                run.SetValue(ValueName, _command, RegistryValueKind.String);
            return StartupTaskState.Enabled;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Autostart", $"Reading the Run value failed: {ex.Message}");
            return null;
        }
    }

    private static bool IsDisabledByUser()
    {
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKeyPath);
        return approved?.GetValue(ValueName) is byte[] { Length: > 0 } data && (data[0] & ApprovedDisabledBit) != 0;
    }
}
