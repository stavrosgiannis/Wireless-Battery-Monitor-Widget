using System.Diagnostics;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Core.Providers;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

namespace Wireless_Battery_Monitor_Widget.Providers.SteelSeries;

/// <summary>
/// Reads the headset battery of a SteelSeries Arctis Nova Pro Wireless through its base station: sends the
/// status request 06 B0 and decodes the reply (<see cref="SteelSeriesStatus"/>).
/// </summary>
internal sealed partial class SteelSeriesBatteryReader : IWatchingBatteryReader
{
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
                if (SteelSeriesStatus.IsOffline(status)) continue;
                result.Add(SteelSeriesStatus.ToDevice(path, status));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine($"[SteelSeries] {path}: {ex.Message}");
            }
        }
        SyncListeners(paths);
        return result;
    }

    private static async Task<byte[]?> QueryStatusAsync(HidDevice station, CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(ReplyTimeout);
        try
        {
            await station.WriteAsync(new byte[] { SteelSeriesStatus.RequestId, SteelSeriesStatus.Command }, cts.Token).ConfigureAwait(false);
            while (true)
            {
                var report = await station.ReadAsync(cts.Token).ConfigureAwait(false);
                if (SteelSeriesStatus.IsStatusReply(report)) return report;
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return null; // no reply in time
        }
    }
}
