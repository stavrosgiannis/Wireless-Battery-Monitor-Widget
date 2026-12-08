using System.Diagnostics;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

namespace Wireless_Battery_Monitor_Widget.Providers.SteelSeries;

/// <summary>
/// Reads the headset battery of a SteelSeries Arctis Nova Pro Wireless through its base station.
/// Protocol as documented by the HeadsetControl project: send 06 B0, the reply carries the
/// headset level (0..8) at byte 6 and the headset state at byte 15 (01 offline, 02 charging by
/// cable, 08 online). Byte 7 is the spare battery in the base station's charging slot on the same
/// 0..8 scale (not read by HeadsetControl; Linux-Arctis-Manager names it charge_slot_battery_charge /
/// charger_batt_level, and its 06 B7 battery query returns the same value at byte 3).
/// The station can't tell an empty slot from a flat battery: both read 0 and are hidden.
/// It reports no charging flag for the slot; the slot charges whatever it holds, so a level below
/// full is shown as charging.
/// </summary>
internal sealed partial class SteelSeriesBatteryReader : IWatchingBatteryReader
{
    private const byte StatusRequestId = 0x06;
    private const byte StatusCommand = 0xB0;
    private const int LevelOffset = 6;
    private const int SpareLevelOffset = 7;
    private const int StateOffset = 15;
    private const byte StateOffline = 0x01;
    private const byte StateCableCharging = 0x02;
    private const byte StateOnline = 0x08;
    private const int MaxLevel = 8;
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromMilliseconds(1500);

    public ProviderInfo Info { get; } = new("steelseries", "SteelSeries Arctis Nova Pro",
        ProviderCapabilities.ChargingState | ProviderCapabilities.ExtraBatteries);

    public async Task<IReadOnlyList<WirelessDevice>> ReadAllAsync(CancellationToken token)
    {
        var result = new List<WirelessDevice>();
        var paths = await HidDevice.FindAsync(SteelSeriesDevices.NovaProStatus).ConfigureAwait(false);
        foreach (string path in paths)
        {
            try
            {
                using var station = HidDevice.TryOpen(path);
                if (station is null) continue;

                var status = await QueryStatusAsync(station, token).ConfigureAwait(false);
                if (status is null) continue;
                RememberStatus(path, status);
                if (status[StateOffset] == StateOffline) continue;
                result.Add(ToDevice(path, status));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine($"[SteelSeries] {path}: {ex.Message}");
            }
        }
        SyncListeners(paths);
        return result;
    }

    private static WirelessDevice ToDevice(string path, byte[] status)
    {
        bool? charging = status[StateOffset] switch
        {
            StateCableCharging => true,
            StateOnline => false,
            _ => null,
        };
        var battery = new BatteryState(ToPercent(status[LevelOffset]), charging);
        return new WirelessDevice(path, SteelSeriesDevices.NameOf(path), DeviceKind.Headphones,
            ConnectionType.BaseStation, battery)
        {
            ExtraBatteries = new ValueList<ExtraBattery>(SpareBattery(status[SpareLevelOffset])),
        };
    }

    private static int ToPercent(byte level) => Math.Min((int)level, MaxLevel) * 100 / MaxLevel;

    /// <summary>The spare battery in the charging slot; none when the slot reads 0 or garbage.</summary>
    private static IEnumerable<ExtraBattery> SpareBattery(byte level)
    {
        if (level is > 0 and <= MaxLevel)
            yield return new ExtraBattery(ExtraBatteryKind.ChargingSlot, new BatteryState(ToPercent(level), level < MaxLevel));
    }

    private static async Task<byte[]?> QueryStatusAsync(HidDevice station, CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(ReplyTimeout);
        try
        {
            await station.WriteAsync(new byte[] { StatusRequestId, StatusCommand }, cts.Token).ConfigureAwait(false);
            while (true)
            {
                var report = await station.ReadAsync(cts.Token).ConfigureAwait(false);
                if (report.Length > StateOffset && report[0] == StatusRequestId && report[1] == StatusCommand)
                    return report;
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return null; // no reply in time
        }
    }
}
