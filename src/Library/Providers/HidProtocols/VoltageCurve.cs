namespace Wireless_Battery_Monitor_Widget.Providers.HidProtocols;

/// <summary>
/// Battery voltage → percent for devices that only report millivolts: points from full to empty, linear
/// in between (the same as HeadsetControl's spline_battery_level).
/// </summary>
internal sealed class VoltageCurve((int Millivolts, int Percent)[] points)
{
    /// <summary>Lowest voltage on the curve; anything below is not a plausible reading.</summary>
    public int MinMillivolts => points[^1].Millivolts;

    public int Percent(int millivolts)
    {
        for (int i = 0; i < points.Length; i++)
        {
            if (millivolts >= points[i].Millivolts) return points[i].Percent;
            if (i < points.Length - 1 && millivolts >= points[i + 1].Millivolts)
            {
                var (hiMv, hiP) = points[i];
                var (loMv, loP) = points[i + 1];
                return loP + (millivolts - loMv) * (hiP - loP) / (hiMv - loMv);
            }
        }
        return 0;
    }
}
