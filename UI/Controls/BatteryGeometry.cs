using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Wireless_Battery_Monitor_Widget.UI.Controls;

/// <summary>
/// Builds the battery icon as one even-odd path on whole device pixels: rounded body, terminal nub,
/// charge level that touches the outline (a full battery is one solid block), and an optional bolt.
/// All straight edges lie on pixel boundaries, so nothing is anti-aliased into a gap or a seam.
/// </summary>
internal static class BatteryGeometry
{
    // Proportions of the square icon box (in device pixels), tuned for 12..30 px.
    private const double OutlineRatio = 0.075;
    private const double NubWidthRatio = 0.1;
    private const double BodyHeightRatio = 0.64;
    private const double NubHeightRatio = 0.42;
    private const double InnerRadiusRatio = 0.06;
    private const double BoltAspect = 0.7;      // width / height
    private const int MinBoltMarginHeight = 10; // inner height from which the bolt keeps 1 px off the outline

    // Bolt outline on a unit square: top tip, left wing, waist, bottom tip, right wing, waist.
    private static readonly Point[] BoltShape =
        [new(0.74, 0), new(0, 0.6), new(0.40, 0.6), new(0.26, 1), new(1, 0.4), new(0.60, 0.4)];

    /// <param name="sizePx">Edge of the square icon box in device pixels.</param>
    /// <param name="scale">Device pixels per DIP (XamlRoot.RasterizationScale).</param>
    public static Geometry Create(int sizePx, double scale, int percent, bool withBolt)
    {
        var px = new Layout(sizePx);
        var geometry = new PathGeometry { FillRule = FillRule.EvenOdd };
        var figures = geometry.Figures;

        figures.Add(RoundedRect(0, px.Top, px.BodyWidth, px.Top + px.BodyHeight, px.OuterRadius, scale));
        figures.Add(Rect(px.BodyWidth, px.NubTop, sizePx, px.NubTop + px.NubHeight, scale));

        int fill = px.FillWidth(percent);
        if (fill == 0)
            figures.Add(RoundedRect(px.InnerLeft, px.InnerTop, px.InnerRight, px.InnerBottom, px.InnerRadius, scale));
        else if (fill < px.InnerWidth)
            figures.Add(EmptyPart(px.InnerLeft + fill, px, scale));

        // Inside the level the bolt is a hole, on the empty part it is solid (even-odd).
        if (withBolt) figures.Add(Bolt(px, scale));
        return geometry;
    }

    /// <summary>Everything in whole device pixels.</summary>
    private readonly struct Layout
    {
        public Layout(int size)
        {
            Outline = Math.Max(1, (int)Math.Round(size * OutlineRatio));
            NubWidth = Math.Max(1, (int)Math.Round(size * NubWidthRatio));
            BodyWidth = size - NubWidth;
            BodyHeight = (int)Math.Round(size * BodyHeightRatio);
            Top = (size - BodyHeight) / 2;
            InnerRadius = Math.Max(1, (int)Math.Round(size * InnerRadiusRatio));

            int nub = (int)Math.Round(BodyHeight * NubHeightRatio);
            NubHeight = (BodyHeight - nub) % 2 == 0 ? nub : nub + 1; // centered on whole pixels
            NubTop = Top + (BodyHeight - NubHeight) / 2;
        }

        public int Outline { get; }
        public int NubWidth { get; }
        public int BodyWidth { get; }
        public int BodyHeight { get; }
        public int Top { get; }
        public int InnerRadius { get; }
        public int NubHeight { get; }
        public int NubTop { get; }

        public int OuterRadius => Outline + InnerRadius;
        public int InnerLeft => Outline;
        public int InnerRight => BodyWidth - Outline;
        public int InnerTop => Top + Outline;
        public int InnerBottom => Top + BodyHeight - Outline;
        public int InnerWidth => InnerRight - InnerLeft;
        public int InnerHeight => InnerBottom - InnerTop;

        /// <summary>
        /// Level width in pixels. Any charge above 0 shows a visible sliver next to the outline; anything
        /// below 100 % keeps a visible gap before the right edge, so full is only drawn when it is full.
        /// </summary>
        public int FillWidth(int percent)
        {
            if (percent <= 0) return 0;
            if (percent >= 100) return InnerWidth;
            int min = InnerRadius + 1;
            int max = Math.Max(min, InnerWidth - InnerRadius - 1);
            return Math.Clamp((int)Math.Round(InnerWidth * percent / 100.0), min, max);
        }
    }

    /// <summary>The not-yet-charged right part of the inside: straight left edge, rounded right corners.</summary>
    private static PathFigure EmptyPart(int cut, Layout px, double scale)
    {
        int r = px.InnerRadius;
        return Figure(scale, new Point(cut, px.InnerTop),
            Line(px.InnerRight - r, px.InnerTop), Arc(px.InnerRight, px.InnerTop + r, r),
            Line(px.InnerRight, px.InnerBottom - r), Arc(px.InnerRight - r, px.InnerBottom, r),
            Line(cut, px.InnerBottom));
    }

    private static PathFigure Bolt(Layout px, double scale)
    {
        int margin = px.InnerHeight >= MinBoltMarginHeight ? 1 : 0;
        int height = px.InnerHeight - 2 * margin;
        int width = Math.Max(3, (int)Math.Round(height * BoltAspect));
        int left = (int)Math.Round((px.BodyWidth - width) / 2.0);
        int top = px.InnerTop + margin;

        var points = BoltShape.Select(p => new Point(left + p.X * width, top + p.Y * height)).ToArray();
        return Figure(scale, points[0], points.Skip(1).Select(p => Line(p.X, p.Y)).ToArray());
    }

    private static PathFigure RoundedRect(int left, int top, int right, int bottom, int r, double scale) =>
        Figure(scale, new Point(left + r, top),
            Line(right - r, top), Arc(right, top + r, r),
            Line(right, bottom - r), Arc(right - r, bottom, r),
            Line(left + r, bottom), Arc(left, bottom - r, r),
            Line(left, top + r), Arc(left + r, top, r));

    private static PathFigure Rect(int left, int top, int right, int bottom, double scale) =>
        Figure(scale, new Point(left, top), Line(right, top), Line(right, bottom), Line(left, bottom));

    // Segments are described in pixels and converted to DIPs in Figure().
    private static (Point To, double Radius) Line(double x, double y) => (new Point(x, y), 0);

    private static (Point To, double Radius) Arc(double x, double y, int radius) => (new Point(x, y), radius);

    private static PathFigure Figure(double scale, Point start, params (Point To, double Radius)[] segments)
    {
        var figure = new PathFigure { StartPoint = ToDips(start, scale), IsClosed = true, IsFilled = true };
        foreach (var (to, radius) in segments)
        {
            figure.Segments.Add(radius == 0
                ? new LineSegment { Point = ToDips(to, scale) }
                : new ArcSegment
                {
                    Point = ToDips(to, scale),
                    Size = new Size(radius / scale, radius / scale),
                    SweepDirection = SweepDirection.Clockwise,
                });
        }
        return figure;
    }

    private static Point ToDips(Point px, double scale) => new(px.X / scale, px.Y / scale);
}
