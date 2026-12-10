using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Services.Settings;
using Wireless_Battery_Monitor_Widget.UI.Controls;

namespace Wireless_Battery_Monitor_Widget.UI
{
    /// <summary>
    /// How the pill is drawn ("Aussehen"): style (framed, frameless, one capsule per device), background
    /// plate, what each device shows, one row or two, icon size and battery look.
    /// "Automatisch" content or layout gives several candidate <see cref="Arrangement"/>s, from the widest
    /// to the most compact; their widths are measured once per render (in <c>MeasureHost</c>, never shown)
    /// and placement takes the first that fits a free gap of the taskbar (TaskbarWindow.Placement.cs).
    /// </summary>
    public sealed partial class TaskbarWindow
    {
        private const double SegmentInnerHeight = SegmentHeight - 6; // minus pill padding and border
        private const double RowGlyphSize = 15, RowBatterySize = 17, RowFontSize = 12;
        private const double GridGlyphSize = 10, GridBatterySize = 12, GridFontSize = 10;
        private const double IconMargin = 2;      // DIPs kept between an icon and the segment's edge
        private const double CapsuleRowSpacing = 2;
        private const int GridMinDevices = 3;     // two rows only from three devices on
        private static readonly Color DarkPlate = Color.FromArgb(0xFF, 0x2C, 0x2C, 0x2C);  // the flyouts' dark surface
        private static readonly Color LightPlate = Color.FromArgb(0xFF, 0xFC, 0xFC, 0xFC); // and light surface

        /// <param name="Content">What each device shows (never <see cref="PillContent.Auto"/>).</param>
        /// <param name="IsGrid">Two rows instead of one.</param>
        private readonly record struct Arrangement(PillContent Content, bool IsGrid);

        /// <param name="IsGhost">A device that just went, shown while it fades out.</param>
        private sealed record PillItem(WirelessDevice Device, bool IsGhost);

        /// <summary>
        /// One device in the pill: the element in the grid, the surface that lights up under the mouse
        /// and the highlight layer of the effects.
        /// </summary>
        private sealed record Segment(FrameworkElement Cell, Border Surface, UIElement Flash);

        private static readonly PillContent[] AutoContents =
            [PillContent.IconBatteryPercent, PillContent.BatteryPercent, PillContent.PercentOnly];

        private readonly Dictionary<Arrangement, double> _candidateWidths = [];
        private readonly List<Segment> _segments = [];
        private List<PillItem> _items = [];
        private List<Arrangement> _candidates = [];
        private Arrangement? _applied;
        private Brush _accent = new SolidColorBrush(Colors.Transparent); // highlight of the flash effect

        /// <summary>The arrangements to try, widest first: one, or several when content or layout is automatic.</summary>
        private List<Arrangement> Arrangements(int deviceCount)
        {
            PillContent[] contents = _content == PillContent.Auto ? AutoContents : [_content];
            bool canGrid = deviceCount >= GridMinDevices;
            bool[] grids = _layout switch
            {
                PillLayout.Grid => [canGrid],
                PillLayout.Auto when canGrid => [false, true],
                _ => [false],
            };
            return contents.SelectMany(content => grids.Select(isGrid => new Arrangement(content, isGrid))).ToList();
        }

        /// <summary>Puts the devices into the pill in this arrangement.</summary>
        private void ShowArrangement(Arrangement arrangement, bool animate)
        {
            _applied = arrangement;
            _segments.Clear();
            Pill.Child = BuildPanel(arrangement, _segments, animate);
        }

        /// <summary>The pill's width (DIPs) in an arrangement, measured once per render.</summary>
        private double CandidateWidth(Arrangement arrangement)
        {
            if (_candidateWidths.TryGetValue(arrangement, out double width)) return width;
            var panel = BuildPanel(arrangement, segments: null, animate: false);
            MeasureHost.Children.Add(panel);
            panel.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            width = panel.DesiredSize.Width + PillChromeWidth; // read before removing: that resets it
            MeasureHost.Children.Clear();
            _candidateWidths[arrangement] = width;
            return width;
        }

        /// <summary>What the pill adds around its devices: plate margin, outline, padding.</summary>
        private double PillChromeWidth =>
            PillPlate.Margin.Left + PillPlate.Margin.Right + Pill.BorderThickness.Left + Pill.BorderThickness.Right
            + Pill.Padding.Left + Pill.Padding.Right;

        /// <summary>Outline and fill of the pill for the style, and the background plate.</summary>
        private void ApplyChrome()
        {
            Pill.Style = (Style)Root.Resources[_style == PillStyle.Framed ? "FramedPillStyle" : "PlainPillStyle"];
            PillPlate.Background = _style == PillStyle.Capsules ? null : PlateBrush();
        }

        /// <summary>The solid background in the theme's base color, at the chosen opacity (0: none).</summary>
        private Brush? PlateBrush()
        {
            if (_backgroundOpacity <= 0) return null;
            var color = Root.RequestedTheme == ElementTheme.Light ? LightPlate : DarkPlate;
            color.A = (byte)Math.Round(_backgroundOpacity * 255 / 100.0);
            return new SolidColorBrush(color);
        }

        /// <summary>
        /// The device grid: one row, or two (filled row by row). Framed pills get a thin divider between
        /// the columns, capsules a little more room.
        /// </summary>
        private Grid BuildPanel(Arrangement arrangement, List<Segment>? segments, bool animate)
        {
            int rows = arrangement.IsGrid ? 2 : 1;
            int columns = Math.Max(1, (_items.Count + rows - 1) / rows);
            bool isCapsules = _style == PillStyle.Capsules;
            bool hasDividers = _style == PillStyle.Framed;
            double rowSpacing = arrangement.IsGrid && isCapsules ? CapsuleRowSpacing : 0;
            double rowHeight = (SegmentInnerHeight - (rows - 1) * rowSpacing) / rows;
            int step = hasDividers ? 2 : 1;

            var grid = new Grid
            {
                ColumnSpacing = isCapsules ? 4 : 2,
                RowSpacing = rowSpacing,
                VerticalAlignment = VerticalAlignment.Center,
            };
            for (int r = 0; r < rows; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int c = 0; c < columns * step - (step - 1); c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            for (int i = 0; i < _items.Count; i++)
            {
                var segment = CreateSegment(_items[i], arrangement, rowHeight, animate);
                Grid.SetRow(segment.Cell, i / columns);
                Grid.SetColumn(segment.Cell, i % columns * step);
                grid.Children.Add(segment.Cell);
                segments?.Add(segment);
            }
            if (hasDividers)
            {
                for (int c = 0; c < columns - 1; c++)
                {
                    var divider = new Rectangle { Style = (Style)Root.Resources["SegmentDividerStyle"] };
                    if (arrangement.IsGrid) divider.Height = SegmentInnerHeight - 8;
                    Grid.SetColumn(divider, c * 2 + 1);
                    Grid.SetRowSpan(divider, rows);
                    grid.Children.Add(divider);
                }
            }
            return grid;
        }

        private Segment CreateSegment(PillItem item, Arrangement arrangement, double rowHeight, bool animate)
        {
            var device = item.Device;
            int percent = device.Battery?.Percent ?? 0;
            bool charging = device.Battery?.IsCharging == true;
            var content = CreateContent(device, arrangement, rowHeight);

            bool isCapsule = _style == PillStyle.Capsules;
            var cornerRadius = new CornerRadius(isCapsule ? rowHeight / 2 : 4);
            var flash = new Border { Background = _accent, CornerRadius = cornerRadius, Opacity = 0, IsHitTestVisible = false };
            var layers = new Grid { Children = { flash, content } };
            double padding = arrangement.IsGrid ? 5 : 8;
            var segment = new Border
            {
                Child = layers,
                Height = rowHeight,
                Padding = new Thickness(padding, 0, padding, 0),
                CornerRadius = cornerRadius,
            };
            if (isCapsule) segment.Style = (Style)Root.Resources["CapsuleStyle"];
            else segment.Background = new SolidColorBrush(Colors.Transparent); // hit-testable for hover

            // A capsule sits on its own background plate.
            FrameworkElement cell = isCapsule
                ? new Border { Child = segment, CornerRadius = cornerRadius, Background = PlateBrush() }
                : segment;

            // Kept in Tag too: tooltips are taken off while the pill is held or dragged (ShowToolTips).
            cell.Tag = $"{device.Name} · {percent}%" + (charging ? " · lädt" : "")
                + string.Concat(device.ExtraBatteries.Select(extra => $" · {ExtraBatteryShortText(extra.Kind)} {extra.State.Percent}%"));
            ToolTipService.SetToolTip(cell, cell.Tag);
            segment.PointerEntered += (s, _) =>
            {
                if (!IsCursorOverPill()) return; // a stale pointer position after a rebuild
                var b = (Border)s;
                b.Background = new SolidColorBrush(b.ActualTheme == ElementTheme.Light
                    ? ColorHelper.FromArgb(0x0F, 0, 0, 0)
                    : ColorHelper.FromArgb(0x15, 255, 255, 255));
            };
            segment.PointerExited += (s, _) => EndHover((Border)s);

            if (item.IsGhost)
            {
                if (animate) PlayExit(cell, flash);
            }
            else
            {
                if (_blinkWhenLow && !charging && _look.Levels.IsLow(percent)) Pulse(content);
                if (animate && _entering.Contains(device.Id)) PlayEntry(cell, flash, onLoad: true);
            }
            return new Segment(cell, segment, flash);
        }

        /// <summary>Back to the resting fill: the capsule style's, or transparent (still hit-testable).</summary>
        private void EndHover(Border surface)
        {
            if (_style == PillStyle.Capsules) surface.ClearValue(Border.BackgroundProperty);
            else surface.Background = new SolidColorBrush(Colors.Transparent);
        }

        /// <summary>
        /// The pointer left the pill: no segment stays lit. The pill does not always hear that the pointer
        /// left (it never takes focus; a fast move or a rebuild under the cursor), so the placement timer
        /// also calls this whenever the cursor is elsewhere.
        /// </summary>
        private void EndAllHover()
        {
            foreach (var segment in _segments) EndHover(segment.Surface);
        }

        private bool IsCursorOverPill()
        {
            if (!Interop.Native.GetCursorPos(out var cursor)) return false;
            var b = _lastBounds;
            return cursor.X >= b.X && cursor.X < b.X + b.Width && cursor.Y >= b.Y && cursor.Y < b.Y + b.Height;
        }

        /// <summary>Device icon, battery and percentage, as far as the arrangement shows them.</summary>
        private StackPanel CreateContent(WirelessDevice device, Arrangement arrangement, double rowHeight)
        {
            int percent = device.Battery?.Percent ?? 0;
            bool charging = device.Battery?.IsCharging == true;
            bool isGrid = arrangement.IsGrid;
            double maxIcon = rowHeight - 2 * IconMargin;
            double glyphSize = Math.Min((isGrid ? GridGlyphSize : RowGlyphSize) * _iconScale, maxIcon);
            double batterySize = Math.Round(Math.Min((isGrid ? GridBatterySize : RowBatterySize) * _iconScale, maxIcon));

            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = isGrid ? 4 : 6,
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (arrangement.Content is PillContent.IconBatteryPercent or PillContent.IconBattery)
                content.Children.Add(new FontIcon { Glyph = Glyphs.ForDevice(device.Kind), FontSize = glyphSize });
            if (arrangement.Content is not PillContent.PercentOnly)
                content.Children.Add(BatteryIcon.Create(percent, charging, batterySize, _look));
            if (arrangement.Content is not PillContent.IconBattery)
            {
                content.Children.Add(new TextBlock
                {
                    Text = $"{percent}%",
                    FontSize = isGrid ? GridFontSize : RowFontSize,
                    FontWeight = FontWeights.SemiBold,
                    // The default line box includes the font's tall ascent and its descent, so centering it
                    // put the digits about 1.5 px below the icons. Tight spans cap height to baseline, which is
                    // exactly the digits, so they center on the same line as the device glyph and the battery.
                    TextLineBounds = TextLineBounds.Tight,
                    VerticalAlignment = VerticalAlignment.Center,
                });
            }
            return content;
        }

        private static string ExtraBatteryShortText(ExtraBatteryKind kind) => kind switch
        {
            ExtraBatteryKind.ChargingSlot => "Basis",
            ExtraBatteryKind.ChargingCase => "Case",
            _ => "Zusatzakku",
        };

        /// <summary>The Windows accent color (it can change any time, so it is read on every render).</summary>
        private static Color AccentColor() =>
            new Windows.UI.ViewManagement.UISettings().GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);
    }
}
