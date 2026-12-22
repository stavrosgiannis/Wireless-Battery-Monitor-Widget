using System.Globalization;
using System.Reflection;
using System.Text;
using Microsoft.Win32;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;
using Wireless_Battery_Monitor_Widget.Infrastructure.DeviceReader;

namespace Wireless_Battery_Monitor_Widget.Services.Diagnostics;

/// <summary>Collects a <see cref="DeviceReport"/> (a few hundred milliseconds of device queries).</summary>
public sealed class DeviceReportBuilder(BatteryMonitor monitor, DeviceReaderHost host)
{
    private const int FirstWindows11Build = 22000;

    /// <summary>The release version, e.g. "1.2.3", or "1.2.3-dev.4" for a build 4 commits after v1.2.3
    /// (build/Versioning.targets). Packaged and portable builds show the same text. Read from the app's exe
    /// (the entry assembly): only the app project imports Versioning.targets, so this class's own assembly
    /// would not carry the release version once it lives outside the app.</summary>
    public static string AppVersion { get; } = ReadAppVersion();

    private static string ReadAppVersion()
    {
        var assembly = Assembly.GetEntryAssembly() ?? typeof(DeviceReportBuilder).Assembly;
        string? informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrEmpty(informational))
        {
            // "1.2.3+abcdef0": drop the commit the SDK appends.
            int plus = informational.IndexOf('+', StringComparison.Ordinal);
            return plus < 0 ? informational : informational[..plus];
        }
        return assembly.GetName().Version?.ToString(3) ?? "?";
    }

    public async Task<DeviceReport> BuildAsync()
    {
        var hid = await TryFindAsync(HidInventory.FindAsync).ConfigureAwait(false);
        var bluetooth = await TryFindAsync(BluetoothInventory.FindAsync).ConfigureAwait(false);

        var text = new StringBuilder();
        AppendRecognized(text, monitor.Devices);
        AppendHid(text, hid);
        AppendBluetooth(text, bluetooth);
        return new DeviceReport(AppVersion, WindowsVersion(), text.ToString().TrimEnd());
    }

    /// <summary>One failing part (e.g. Bluetooth off) must not cost the rest of the report; null = "could not be read".</summary>
    private static async Task<IReadOnlyList<T>?> TryFindAsync<T>(Func<Task<IReadOnlyList<T>>> find)
    {
        try
        {
            return await find().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            AppLog.Error("DeviceReport", $"{typeof(T).Name}: {ex}");
            return null;
        }
    }

    /// <summary>"Windows 11 24H2 (10.0.26100.4652)".</summary>
    public static string WindowsVersion()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        string build = key?.GetValue("CurrentBuild") as string ?? Environment.OSVersion.Version.Build.ToString(CultureInfo.InvariantCulture);
        string ubr = key?.GetValue("UBR") is int u ? u.ToString(CultureInfo.InvariantCulture) : "0";
        string release = key?.GetValue("DisplayVersion") as string ?? "";
        int.TryParse(build, NumberStyles.Integer, CultureInfo.InvariantCulture, out int buildNumber);
        string name = buildNumber >= FirstWindows11Build ? "Windows 11" : "Windows 10";
        return $"{name} {release} (10.0.{build}.{ubr})".Replace("  ", " ");
    }

    private void AppendRecognized(StringBuilder text, IReadOnlyList<WirelessDevice> devices)
    {
        string state = host.Current is { } reader ? $"device state {reader.Info.Version}, BatteryHub {reader.Info.Commit}" : "no device reader";
        text.AppendLine(CultureInfo.InvariantCulture, $"Recognized by the app ({state}):");
        if (devices.Count == 0) text.AppendLine("- none");
        foreach (var d in devices)
        {
            string battery = d.Battery is { } b ? $"{b.Percent}%" + (b.IsCharging == true ? ", charging" : "") : "no level";
            text.AppendLine(CultureInfo.InvariantCulture, $"- {BluetoothInventory.RedactPersonalName(d.Name)} · {d.Kind} · {d.Connection} · {battery}");
        }
        text.AppendLine();
    }

    private static void AppendHid(StringBuilder text, IReadOnlyList<HidCollectionInfo>? collections)
    {
        text.AppendLine("USB HID (peripheral vendors and vendor-defined collections):");
        if (collections is null) { text.AppendLine("- could not be read").AppendLine(); return; }
        if (collections.Count == 0) text.AppendLine("- none");
        foreach (var device in collections.GroupBy(c => (c.VendorId, c.ProductId)))
        {
            string manufacturer = device.Select(c => c.Manufacturer).FirstOrDefault(s => s is not null) ?? "?";
            string product = device.Select(c => c.Product).FirstOrDefault(s => s is not null) ?? "?";
            text.AppendLine(CultureInfo.InvariantCulture, $"- {device.Key.VendorId:X4}:{device.Key.ProductId:X4} \"{manufacturer}\" \"{product}\"");
            foreach (var c in device)
            {
                string mi = c.Interface is int i ? $"MI {i:X2} · " : "";
                text.AppendLine(CultureInfo.InvariantCulture, $"  {mi}usage {c.UsagePage:X4}:{c.Usage:X4} · in {c.InputLength} / out {c.OutputLength} / feature {c.FeatureLength}");
            }
        }
        text.AppendLine();
    }

    private static void AppendBluetooth(StringBuilder text, IReadOnlyList<BluetoothDeviceInfo>? devices)
    {
        text.AppendLine("Bluetooth (connected):");
        if (devices is null) { text.AppendLine("- could not be read"); return; }
        if (devices.Count == 0) text.AppendLine("- none");
        foreach (var d in devices)
        {
            string kind = d.IsLowEnergy ? "LE" : "Classic";
            string cls = d.ClassOrAppearance is { } c ? $" · {(d.IsLowEnergy ? "appearance" : "class")} {c}" : "";
            text.AppendLine(CultureInfo.InvariantCulture, $"- {d.Name} · {kind}{cls} · battery in Windows: {(d.HasBatteryValue ? "yes" : "no")}");
        }
    }
}
