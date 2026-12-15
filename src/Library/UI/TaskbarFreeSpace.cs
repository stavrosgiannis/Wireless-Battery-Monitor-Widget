namespace Wireless_Battery_Monitor_Widget.UI;

/// <summary>A horizontal pixel range [Left, Right) on a taskbar.</summary>
internal readonly record struct PixelRange(int Left, int Right)
{
    public int Width => Right - Left;
}

/// <summary>Where on a taskbar the pill may go: the gaps between the shell's own buttons.</summary>
internal static class TaskbarFreeSpace
{
    /// <summary>
    /// The free ranges of the taskbar [<paramref name="left"/>, <paramref name="right"/>) around the
    /// <paramref name="occupied"/> ones, keeping <paramref name="margin"/> pixels to each of them.
    /// Occupied ranges closer than two margins merge, so no tiny gap between two buttons counts as free.
    /// </summary>
    public static List<PixelRange> Free(int left, int right, IEnumerable<PixelRange> occupied, int margin)
    {
        var free = new List<PixelRange>();
        int x = left;
        foreach (var range in occupied
            .Select(r => new PixelRange(Math.Max(left, r.Left - margin), Math.Min(right, r.Right + margin)))
            .Where(r => r.Width > 0)
            .OrderBy(r => r.Left))
        {
            if (range.Left > x) free.Add(new PixelRange(x, range.Left));
            x = Math.Max(x, range.Right);
        }
        if (x < right) free.Add(new PixelRange(x, right));
        return free;
    }

    /// <summary>
    /// The left edge closest to <paramref name="desiredLeft"/> at which a pill of <paramref name="width"/>
    /// lies completely inside one free range; null if it fits in none.
    /// </summary>
    public static int? NearestLeft(int desiredLeft, int width, IReadOnlyList<PixelRange> free)
    {
        int? best = null;
        int bestDistance = int.MaxValue;
        foreach (var range in free)
        {
            if (range.Width < width) continue;
            int left = Math.Clamp(desiredLeft, range.Left, range.Right - width);
            int distance = Math.Abs(left - desiredLeft);
            if (distance < bestDistance)
            {
                best = left;
                bestDistance = distance;
            }
        }
        return best;
    }
}
