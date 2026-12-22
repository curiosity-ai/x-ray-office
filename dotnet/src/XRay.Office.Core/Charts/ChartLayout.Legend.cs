using System.Globalization;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;

namespace XRay.Office.Core.Charts;

/// <summary>Where a file puts a chart's legend, as fractions of the chart.</summary>
/// <remarks>
/// OOXML's <c>c:legend/c:layout/c:manualLayout</c>. The position and the size are two statements:
/// a legend that was only dragged states a position, and one that was also resized states both.
/// </remarks>
/// <param name="Position">The legend's top left corner, or null where it stands by itself.</param>
/// <param name="Size">Its width and height, or null when it is as large as its entries.</param>
public readonly record struct ChartLegendPlacement(
    (double X, double Y)? Position, (double Width, double Height)? Size);

public sealed partial record ChartPlot
{
    /// <summary>Where the file puts the legend, or null when it is placed by its side alone.</summary>
    public ChartLegendPlacement? LegendPlacement { get; init; }

    /// <summary>
    /// Where the file puts the top left corner of the main title, as fractions of the chart, or
    /// null when it is centred at the top.
    /// </summary>
    /// <remarks>
    /// The plot area gives up the title's room either way (<c>lcl_createTitle</c>,
    /// <c>chart2/source/view/main/ChartView.cxx</c>).
    /// </remarks>
    public (double X, double Y)? TitlePosition { get; init; }

    /// <summary>Whether the legend lies over the plot area, which then gives it no room.</summary>
    public bool LegendOverlaps { get; init; }

    /// <summary>
    /// Whether the legend stands in the chart's top right corner rather than half way down its
    /// right-hand side — <c>c:legendPos val="tr"</c>.
    /// </summary>
    public bool LegendInCorner { get; init; }

    /// <summary>The box drawn behind the legend, or null for none.</summary>
    public ChartLabelFrame? LegendFrame { get; init; }

    /// <summary>
    /// Whether one series' entries go in front of the entries already listed.
    /// </summary>
    /// <remarks>
    /// The per-series half of <see cref="LegendReversed"/>. A chart may hold a stacked group and
    /// one that is not, and <c>createLegendEntries</c> asks each series.
    /// </remarks>
    /// <param name="series">The series.</param>
    internal bool ListsFirst(ChartSeries series)
    {
        bool stacked = series.Group?.IsStacked ?? (IsStacked || IsPercentStacked);

        return Direction == ChartBarDirection.Bar && IsBarLike
            ? !stacked
            : Legend is ChartLegendPosition.Left or ChartLegendPosition.Right && stacked;
    }
}

public sealed partial record ChartSeries
{
    /// <summary>
    /// Whether the legend lists the series; false when the file deletes its entry
    /// (<c>c:legendEntry/c:delete</c>).
    /// </summary>
    public bool InLegend { get; init; } = true;

    /// <summary>
    /// Which of the points a legend of points leaves out, or null when it lists them all.
    /// </summary>
    public IReadOnlyList<bool>? PointsNotInLegend { get; init; }

    /// <summary>
    /// Whether every point of the series is a colour of its own, which makes the legend list the
    /// points rather than the series (<c>c:varyColors</c> on a chart of one series).
    /// </summary>
    public bool VariesByPoint { get; init; }
}

public static partial class ChartLayout
{
    /// <summary>How long an entry's name may be before it is cut.</summary>
    /// <remarks><c>lcl_createTextShapes</c>, <c>VLegend.cxx</c>.</remarks>
    private const int LongestLegendName = 520;

    /// <summary>What one legend row draws: a name and the sample beside it.</summary>
    /// <param name="Name">The series' or category's name.</param>
    /// <param name="Fill">The sample's fill, or null.</param>
    /// <param name="Line">The sample's line colour, or null.</param>
    /// <param name="Width">The sample's line width.</param>
    /// <param name="IsLine">
    /// Whether the sample is a line, with or without a symbol on it, rather than a filled box.
    /// </param>
    /// <param name="Dash">The sample line's dash array, or null for solid.</param>
    /// <param name="Cap">The sample line's cap, which is what makes a dotted key dotted.</param>
    /// <param name="Marker">
    /// The symbol drawn over a line sample, or <see cref="ChartMarker.None"/>. Only a line key
    /// carries one: <c>VLegendSymbolFactory::createSymbol</c> reads the explicit symbol on its
    /// <c>LegendSymbolStyle::Line</c> arm alone.
    /// </param>
    /// <param name="MarkerSize">
    /// The symbol's stated size, or null to take the key's own square extent. Never more than that
    /// extent, which is all the source ever draws
    /// (<c>min(rEntryKeyAspectRatio.Width, rEntryKeyAspectRatio.Height)</c>): a 15 pt symbol would
    /// otherwise cover the entry's name.
    /// </param>
    /// <param name="IsCircle">
    /// Whether the key is <c>LegendSymbolStyle::Circle</c> — a series with no plotter, see
    /// <see cref="ChartSeries.IsUnsupported"/>.
    /// </param>
    private readonly record struct LegendEntry(
        string Name,
        Colour? Fill,
        Colour? Line,
        Length Width,
        bool IsLine,
        IReadOnlyList<Length>? Dash,
        LineCap Cap = LineCap.Butt,
        ChartMarker Marker = ChartMarker.None,
        Length? MarkerSize = null,
        bool IsCircle = false);

    /// <summary>One name, wrapped and measured.</summary>
    private readonly record struct LegendName(string[] Lines, DocSize Size);

    /// <summary>A legend laid out against its own top left corner.</summary>
    private sealed class LegendGrid
    {
        public required List<LegendEntry> Entries { get; init; }
        public required LegendName[] Names { get; init; }
        public required DocSize Size { get; init; }

        /// <summary>
        /// The room one entry takes, which is what a legend placed by hand is given on its side.
        /// </summary>
        public required DocSize OneEntry { get; init; }

        public required Length[] ColumnWidths { get; init; }
        public required Length[] RowHeights { get; init; }
        public required DocSize Key { get; init; }
        public required Length KeyGap { get; init; }
        public required Length PaddingX { get; init; }
        public required Length PaddingY { get; init; }
        public required Length OffsetX { get; init; }
        public required Length OffsetY { get; init; }

        /// <summary>The height of a line of text, which a key is centred on.</summary>
        public required Length LineHeight { get; init; }
    }

    /// <summary>
    /// The legend: one key and one name per entry.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The grid comes from <see cref="LegendOf"/>, so what is drawn and what was reserved cannot
    /// disagree: entries are dealt across each row and then down, which is the order
    /// <c>lcl_placeLegendEntries</c> fills its columns in. A side legend is centred on the frame's
    /// vertical middle and set against its far edge, a top or bottom one centred horizontally —
    /// <c>lcl_getDefaultPosition</c>'s <c>LINE_END</c> anchored <c>RIGHT</c> at one legend margin
    /// from the page edge, and so on for the other three.
    /// </para>
    /// <para>
    /// A legend may lie over the plot, dragged there or told to, so one that can is drawn among
    /// the shapes: the boxes and lines are painted before the series are.
    /// </para>
    /// </remarks>
    private static void AddLegend(
        ChartPlot plot,
        DocRect frame,
        ChartText measurer,
        List<ChartBox> boxes,
        List<ChartLine> lines,
        List<ChartLabel> labels,
        List<ChartShape> shapes)
    {
        DocRect space = LegendSpace(plot, frame, measurer);
        if (LegendOf(plot, frame, space, measurer) is not { } legend) return;

        DocPoint origin = LegendAt(plot, frame, space, legend);
        bool onTop = plot.LegendFrame is not null || plot.LegendPlacement is not null
                     || plot.LegendOverlaps || plot.LegendInCorner;

        if (plot.LegendFrame is { } box && (box.Fill is not null || box.Line is not null))
        {
            shapes.Add(new ChartShape(
                Rectangle(new DocRect(origin.X, origin.Y, legend.Size.Width, legend.Size.Height)),
                box.Fill, box.Line, box.LineWidth));
        }

        int columns = legend.ColumnWidths.Length;
        Length columnX = origin.X + legend.PaddingX;

        for (int column = 0; column < columns; column++)
        {
            Length rowY = origin.Y + legend.PaddingY;

            for (int row = 0; row < legend.RowHeights.Length; row++)
            {
                long at = column + ((long)row * columns);
                if (at >= legend.Entries.Count) break;

                AddLegendKey(
                    legend.Entries[(int)at],
                    legend.Key,
                    new DocPoint(columnX, rowY + ((legend.LineHeight - legend.Key.Height) / 2)),
                    onTop, boxes, lines, shapes);

                LegendName name = legend.Names[(int)at];
                Length one = name.Size.Height / Math.Max(1, name.Lines.Length);

                // No TextShapeInsetX: a legend entry's name is the one chart text that is not
                // drawn in a shape carrying one. See LegendOf.
                for (int line = 0; line < name.Lines.Length; line++)
                {
                    labels.Add(new ChartLabel(
                        name.Lines[line],
                        new DocPoint(
                            columnX + legend.Key.Width + legend.KeyGap,
                            rowY + (one * (line + 0.5))),
                        ChartLabelAnchor.LeftMiddle,
                        plot.LegendFont,
                        plot.LegendColour,
                        Family: plot.LegendFamily,
                        IsBold: plot.LegendBold,
                        IsLeftAligned: true));
                }

                rowY += legend.RowHeights[row] + legend.OffsetY;
            }

            columnX += legend.ColumnWidths[column] + legend.OffsetX;
        }
    }

    /// <summary>One entry's sample.</summary>
    /// <remarks><c>VLegendSymbolFactory::createSymbol</c>'s three arms.</remarks>
    private static void AddLegendKey(
        LegendEntry entry,
        DocSize key,
        DocPoint at,
        bool onTop,
        List<ChartBox> boxes,
        List<ChartLine> lines,
        List<ChartShape> shapes)
    {
        DocPoint middle = new(at.X + (key.Width / 2), at.Y + (key.Height / 2));

        if (entry.IsLine)
        {
            // A line series' key is a horizontal sample of the line itself, drawn across the
            // middle of the space the box would have occupied.
            if (entry.Line is { } sample)
            {
                DocPoint right = new(at.X + key.Width, middle.Y);

                if (onTop)
                {
                    GraphicsPath path = new();
                    path.MoveTo(new DocPoint(at.X, middle.Y));
                    path.LineTo(right);
                    shapes.Add(new ChartShape(
                        path, null, sample, entry.Width, entry.Dash, entry.Cap));
                }
                else
                {
                    lines.Add(new ChartLine(
                        new DocPoint(at.X, middle.Y), right,
                        sample, entry.Width, entry.Dash, entry.Cap));
                }
            }

            // And the series' own symbol on top of it, centred in the key. createSymbol's Line
            // arm draws the rule and *then* createSymbol2D at the key's centre whenever the
            // series carries a symbol, and paints it in the series' colour for both fill and
            // border. Drawing only the rule loses the secondary encoding the reference gives
            // every marked line series; measured on Demick_JetBlue.pptx page 4, whose three keys
            // carry a square, a diamond and a down-arrow. A series that draws no line at all has
            // nothing else in its key.
            if (entry.Marker is not ChartMarker.None && (entry.Line ?? entry.Fill) is { } colour)
            {
                Length room = Smaller(key.Width, key.Height);
                shapes.Add(Marker(
                    entry.Marker, middle, Smaller(entry.MarkerSize ?? room, room), colour, colour));
            }

            return;
        }

        if (entry.IsCircle)
        {
            // min(width, height) across, centred in the key, filled and not outlined.
            if (entry.Fill is { } colour)
            {
                shapes.Add(Marker(
                    ChartMarker.Circle, middle, Smaller(key.Width, key.Height), colour, colour)
                    with { Line = null });
            }

            return;
        }

        DocRect bounds = Rectangle(at.X, at.Y, key.Width, key.Height);

        if (onTop) shapes.Add(new ChartShape(Rectangle(bounds), entry.Fill, entry.Line, entry.Width));
        else boxes.Add(new ChartBox(bounds, entry.Fill, entry.Line, entry.Width));
    }

    /// <summary>Where a legend's top left corner goes.</summary>
    /// <remarks><c>VLegend::changePosition</c>.</remarks>
    private static DocPoint LegendAt(
        ChartPlot plot, DocRect frame, DocRect space, LegendGrid legend)
    {
        if (plot.LegendPlacement?.Position is { } stated)
        {
            // Kept on the page by the size of one entry, as the reference does, and only when
            // that leaves it out of the first quarter of the chart.
            return new DocPoint(
                OnPage(frame.X, frame.Width, stated.X, legend.OneEntry.Width),
                OnPage(frame.Y, frame.Height, stated.Y, legend.OneEntry.Height));
        }

        if (plot.LegendInCorner)
            return new DocPoint(frame.Right - legend.Size.Width, frame.Y);

        bool vertical = plot.Legend is ChartLegendPosition.Left or ChartLegendPosition.Right;

        // A side legend is centred on the page; a top or bottom one is set one legend margin
        // inside what the titles left — lcl_getDefaultPosition's PAGE_START measures its distance
        // from the remaining space's own top rather than from the page's.
        Length y = vertical
            ? frame.Y + ((frame.Height - legend.Size.Height) / 2)
            : plot.Legend == ChartLegendPosition.Top
                ? space.Top + LegendMarginY
                : space.Bottom - LegendMarginY - legend.Size.Height;

        Length x = plot.Legend switch
        {
            ChartLegendPosition.Right => frame.Right - LegendMarginX - legend.Size.Width,
            ChartLegendPosition.Left => frame.X + LegendMarginX,
            _ => frame.X + ((frame.Width - legend.Size.Width) / 2),
        };

        return new DocPoint(x, y);
    }

    private static Length OnPage(Length start, Length extent, double fraction, Length size)
    {
        Length at = extent * fraction;

        if (at + size > extent)
        {
            Length inside = extent - size - Length.FromMm100(30);
            if (inside > extent / 4) at = inside;
        }

        return start + at;
    }

    /// <summary>
    /// The rectangle the legend is fitted into: the frame less the main title, and nothing else.
    /// </summary>
    /// <remarks>
    /// <c>lcl_createLegend</c> is handed <c>maRemainingSpace</c> as it stands after the two
    /// titles and before <c>getAvailablePosAndSizeForDiagram</c> applies the page margin
    /// (<c>ChartView.cxx:1934-1968</c>), so the legend has the whole page less the title to wrap
    /// its entries into.
    /// </remarks>
    private static DocRect LegendSpace(ChartPlot plot, DocRect frame, ChartText measurer)
    {
        Length top = frame.Y;

        if (plot.Title is { Length: > 0 } title)
        {
            top += TitleShape(measurer.For(plot.TitleFamily), title, plot.TitleSize, plot.IsTitleBold,
                         frame.Width * TitleWidthFraction).Height
                   + (frame.Height * PageMargin) + TitleGap;
        }

        return top >= frame.Bottom
            ? DocRect.Empty
            : new DocRect(frame.X, top, frame.Width, frame.Bottom - top);
    }

    /// <summary>The room the plot area gives up to the legend, before the legend's margin.</summary>
    /// <remarks>
    /// <strong>A legend put somewhere by hand still has its side's room, and only one entry's
    /// worth.</strong> <c>VLegend::changePosition</c> moves the legend to where the file says and
    /// then takes the default size off the side it is anchored to, so a legend dragged into the
    /// plot area leaves a gap where it used to be.
    /// </remarks>
    private static DocSize LegendReserve(ChartPlot plot, DocRect frame, ChartText measurer)
    {
        DocRect space = LegendSpace(plot, frame, measurer);
        if (LegendOf(plot, frame, space, measurer) is not { } legend) return default;

        return plot.LegendPlacement?.Position is not null || plot.LegendInCorner
            ? legend.OneEntry
            : legend.Size;
    }

    /// <summary>
    /// Lays the legend's entries out in rows and columns, ported from
    /// <c>lcl_placeLegendEntries</c>, or answers null when there is no legend.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>chart2/source/view/main/VLegend.cxx</c>. Every length is a fraction of the legend's own
    /// font height with a one-millimetre floor — padding <c>0.33</c>, the gap between columns
    /// <c>0.66</c>, the gap between a key and its name <c>0.22</c>, and the key itself <c>0.6</c>
    /// square — all under the comment "#i109336# Improve auto positioning in chart".
    /// </para>
    /// <para>
    /// <strong>A side legend's names wrap at three tenths of the chart's width.</strong> The
    /// legend's own maximum text width is <c>nMaxTextWidth = rRemainingSpace.Width * 3 / 10</c>
    /// for <c>ChartLegendExpansion_HIGH</c> and all the width there is otherwise. Leaving a long
    /// name on one line gave the legend most of the chart: the pies of <c>3495.pptx</c>, whose
    /// legends name whole sentences, were drawn half the size they are.
    /// </para>
    /// <para>
    /// <strong>An entry's name is measured as the plain text, not as a chart text shape.</strong>
    /// It is the one piece of chart text that carries neither <see cref="TextShapeInsetX"/> nor
    /// <see cref="TextShapeInsetY"/>: <c>lcl_createTextShapes</c> calls the <c>OUString</c>
    /// overload of <c>ShapeFactory::createText</c>, which sets no text distances at all, while the
    /// overload that sets them takes an <c>XFormattedString</c> and is reached only from
    /// <c>VTitle</c>. Measured on <c>research/probes/slides-r23</c>'s decks: the gap between a
    /// key's right edge and the name's pen is <strong>2.83, 2.83 and 3.07 pt at a 7, 10 and 14 pt
    /// legend font</strong> — <c>max(1 mm, 0.22 × font)</c> exactly, with nothing added.
    /// </para>
    /// <para>
    /// <strong>A line chart's key is 800 hundredths of a millimetre wide whatever the font
    /// is.</strong> <c>VSeriesPlotter::getPreferredLegendKeyAspectRatio</c> returns
    /// <c>(1000, 1000)</c> — a square — for a filled series, and <c>(800, -1)</c> for one that
    /// draws a line, <c>(1600, -1)</c> when the line is dashed. A negative height means the width
    /// is absolute rather than a ratio, so a line chart's key is 22.7 pt where a bar chart's is
    /// 0.6 em.
    /// </para>
    /// <para>
    /// <strong>And the entries wrap into columns.</strong> A side legend is
    /// <c>ChartLegendExpansion_HIGH</c>: it fits as many rows as the space allows and then starts
    /// another column, so a chart of fourteen series against a short frame is two or three columns
    /// wide rather than one. <c>tdf146463.ods</c> is that chart. A legend whose size the file
    /// states is <c>ChartLegendExpansion_CUSTOM</c> and is filled the other way round, see
    /// <see cref="FillLegend"/>.
    /// </para>
    /// </remarks>
    private static LegendGrid? LegendOf(
        ChartPlot plot, DocRect frame, DocRect space, ChartText measurer)
    {
        if (plot.Legend == ChartLegendPosition.None) return null;

        List<LegendEntry> entries = Entries(plot);
        if (entries.Count == 0) return null;

        // The legend's own face, which is not always the chart's. See ChartPlot.LegendFamily: the
        // room reserved for an entry has to be measured in the face it is drawn in or the box is
        // the wrong width and the plot rectangle's right edge pays for it.
        ChartText text = measurer.For(plot.LegendFamily);

        Length font = plot.LegendFont;
        Length paddingX = Larger(Millimetre, font * 0.33);
        Length offsetX = Larger(Millimetre, font * 0.66);
        Length paddingY = Larger(Millimetre, font * 0.20);
        Length offsetY = Larger(Millimetre, font * 0.20);
        Length keyGap = Larger(Millimetre, font * 0.22);

        Length keyHeight = font * 0.6;
        Length keyWidth = Larger(keyHeight, LineKeyWidth(plot));

        DocSize? stated = plot.LegendPlacement?.Size is { } size
            ? new DocSize(frame.Width * size.Width, frame.Height * size.Height)
            : null;
        DocSize available = stated ?? new DocSize(space.Width, space.Height);

        bool vertical = plot.Legend is ChartLegendPosition.Left or ChartLegendPosition.Right;
        Length wrapAt = vertical && stated is null
            ? available.Width * 0.3
            : available.Width - keyWidth - keyGap;

        LegendName[] names = new LegendName[entries.Count];
        Length widest = Length.Zero;
        Length tallest = Length.Zero;

        for (int at = 0; at < names.Length; at++)
        {
            LegendName name = WrapLegendName(
                text, entries[at].Name, font, plot.LegendBold, wrapAt);
            names[at] = name;
            widest = Larger(widest, name.Size.Width);
            tallest = Larger(tallest, name.Size.Height);
        }

        Length entryWidth = offsetX + keyWidth + keyGap + widest;
        Length entryHeight = offsetY + tallest;

        int columns, rows;

        if (stated is { } box)
        {
            (columns, rows) = FillLegend(names, keyWidth + keyGap, box.Width);
        }
        else if (vertical)
        {
            // HIGH: as many rows as fit, then a second column.
            long fit = entryHeight <= Length.Zero
                ? 0
                : (available.Height - (paddingY * 2.0)).Emu / entryHeight.Emu;

            columns = fit <= 0 ? 0 : (int)Math.Ceiling(names.Length / (double)fit);
            rows = columns == 0 ? 0 : (int)Math.Ceiling(names.Length / (double)columns);
        }
        else
        {
            // WIDE: as many columns as fit, then a second row.
            long fit = entryWidth <= Length.Zero
                ? 0
                : (available.Width - (paddingX * 2.0)).Emu / entryWidth.Emu;

            rows = fit <= 0 ? 0 : (int)Math.Ceiling(names.Length / (double)fit);
            columns = rows == 0 ? 0 : (int)Math.Ceiling(names.Length / (double)rows);
        }

        if (rows <= 0 || columns <= 0) return null;

        // Each column is as wide as its own widest entry and each row as tall as its tallest —
        // the entries are dealt across the row and then down.
        Length[] widths = new Length[columns];
        Length[] heights = new Length[rows];

        for (int at = 0; at < names.Length; at++)
        {
            (int row, int column) = Math.DivRem(at, columns);
            widths[column] = Larger(widths[column], keyWidth + keyGap + names[at].Size.Width);
            heights[row] = Larger(heights[row], names[at].Size.Height);
        }

        Length lineHeight = font;
        foreach (Length height in heights)
        {
            if (font <= Length.Zero || height.Emu / font.Emu > 1) continue;
            lineHeight = height;
            break;
        }

        if (stated is { } given)
        {
            (heights, paddingY, offsetY) = SpreadLegend(heights, given.Height, paddingY, offsetY);
            if (heights.Length == 0) return null;

            (_, paddingX, offsetX) =
                SpreadLegend(widths, given.Width, paddingX, offsetX, keepsAll: true);

            long kept = (long)heights.Length * columns;
            if (kept < entries.Count) entries.RemoveRange((int)kept, entries.Count - (int)kept);
        }

        return new LegendGrid
        {
            Entries = entries,
            Names = names,
            Size = stated ?? new DocSize(
                (paddingX * 2.0) + Sum(widths) + (offsetX * (columns - 1)),
                (paddingY * 2.0) + Sum(heights) + (offsetY * (rows - 1))),
            OneEntry = new DocSize(entryWidth, entryHeight + Larger(Millimetre, font * 0.20)),
            ColumnWidths = widths,
            RowHeights = heights,
            Key = new DocSize(keyWidth, keyHeight),
            KeyGap = keyGap,
            PaddingX = paddingX,
            PaddingY = paddingY,
            OffsetX = offsetX,
            OffsetY = offsetY,
            LineHeight = lineHeight,
        };
    }

    /// <summary>
    /// How many columns and rows a legend of a stated width holds.
    /// </summary>
    /// <remarks>
    /// <c>ChartLegendExpansion_CUSTOM</c>: the entries are dealt along the first row until the
    /// next would not fit, and then in that many columns, or fewer when a later row's names widen
    /// a column until the row no longer fits. One column is always kept.
    /// </remarks>
    private static (int Columns, int Rows) FillLegend(
        LegendName[] names, Length keyed, Length width)
    {
        Length used = Length.Zero;
        int columns = 0;

        foreach (LegendName name in names)
        {
            used += keyed + name.Size.Width;
            if (used > width) break;
            columns++;
        }

        for (columns = Math.Max(1, columns); columns > 1; columns--)
        {
            Length[] widths = new Length[columns];
            for (int at = 0; at < names.Length; at++)
            {
                ref Length one = ref widths[at % columns];
                one = Larger(one, keyed + names[at].Size.Width);
            }

            if (Sum(widths) <= width) break;
        }

        return (columns, (names.Length + columns - 1) / columns);
    }

    /// <summary>
    /// Shares the space a stated extent leaves over its rows or its columns, dropping the rows
    /// there is no room for.
    /// </summary>
    private static (Length[] Kept, Length Padding, Length Offset) SpreadLegend(
        Length[] extents, Length available, Length padding, Length offset, bool keepsAll = false)
    {
        int count = extents.Length;
        Length left = available - Sum(extents);

        // "1mm tolerance for OOXML interop tdf#90404".
        while (!keepsAll && count > 0 && left < -Millimetre)
        {
            count--;
            left += extents[count];
        }

        Length[] kept = count == extents.Length ? extents : extents[..count];
        if (count == 0 || (keepsAll && left < Length.Zero)) return (kept, padding, offset);

        Length usual = (padding * 2.0) + (offset * (count - 1));
        if (left < usual)
        {
            Length even = left / (count + 1);
            return (kept, even, even);
        }

        Length more = (left - usual) / (count + 1);
        return (kept, padding + more, offset + more);
    }

    private static Length Sum(Length[] lengths)
    {
        Length total = Length.Zero;
        foreach (Length one in lengths) total += one;
        return total;
    }

    /// <summary>Wraps an entry's name at a width and measures what is left.</summary>
    /// <remarks>
    /// At spaces, and inside a word only when the word alone is wider than the whole allowance,
    /// which is what EditEngine does with it.
    /// </remarks>
    private static LegendName WrapLegendName(
        ChartText measurer, string name, Length size, bool bold, Length width)
    {
        if (name.Length > LongestLegendName)
        {
            int space = name.IndexOf(' ', 500);
            name = name[..(space > 500 && space <= LongestLegendName ? space : 500)];
        }

        DocSize whole = measurer.Measure(name, size, bold);
        if (whole.Width <= width && !name.AsSpan().ContainsAny('\n', '\r'))
            return new LegendName([name], whole);

        List<string> lines = [];
        Length widest = Length.Zero;
        Length height = Length.Zero;

        foreach (string line in LinesOf(measurer, name, size, bold, width))
        {
            string rest = line;

            while (rest.Length > 0)
            {
                DocSize measured = measurer.Measure(rest, size, bold);
                string taken = rest;

                if (measured.Width > width && rest.Length > 1)
                {
                    int fits = 1;
                    while (fits < rest.Length - 1
                           && measurer.Measure(rest[..(fits + 1)], size, bold).Width <= width)
                    {
                        fits++;
                    }

                    if (fits > 1 && char.IsHighSurrogate(rest[fits - 1])) fits--;
                    taken = rest[..fits];
                    measured = measurer.Measure(taken, size, bold);
                }

                lines.Add(taken);
                widest = Larger(widest, measured.Width);
                height += measured.Height;
                rest = rest[taken.Length..];
            }
        }

        return lines.Count == 0
            ? new LegendName([name], whole)
            : new LegendName([.. lines], new DocSize(widest, height));
    }

    /// <summary>
    /// What the legend lists: the series, or the points of a chart that is one series of
    /// differently coloured points.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>A pie's legend names its categories.</strong> It plots one series, so listing the
    /// series would give a legend of one entry beside a picture of eight wedges;
    /// <c>VLegend</c> takes its entries from the plotter, and <c>PieChart</c> supplies one per
    /// point with that point's own colour (<c>VSeriesPlotter::createLegendEntriesForSeries</c>'s
    /// <c>bVaryColorsByPoint || bIsPie</c> branch). A bar chart of one series whose points vary is
    /// the same case.
    /// </para>
    /// <para>
    /// <strong>And a category with no name of its own is numbered, not skipped.</strong> A chart
    /// part need not state a <c>c:cat</c> at all — <c>barOfPieChart.xlsx</c> and
    /// <c>pieOfPieChart.xlsx</c> state a <c>c:val</c> and nothing else — and LibreOffice then
    /// generates the 1-based index as each category's name, which is
    /// <c>ExplicitCategoriesProvider</c>'s <c>lcl_getGeneratedCategories</c>. Its PDF for
    /// <c>barOfPieChart.xlsx</c> draws a nine-entry legend reading <c>1 2 … 9</c> against a
    /// spreadsheet whose own cells read <c>9 8 … 1</c>.
    /// </para>
    /// <para>
    /// The generation is gated on the chart stating <em>no</em> category sequence at all, not on
    /// an individual name being empty. A stated but blank category is a blank label and stays
    /// one — <c>ExplicitCategoriesProvider</c> generates the whole run or none of it — and
    /// numbering the blanks inside a stated sequence would invent labels on every sparse pie in
    /// the corpus.
    /// </para>
    /// </remarks>
    private static List<LegendEntry> Entries(ChartPlot plot)
    {
        ChartSeries? first = plot.Series.Count > 0 ? plot.Series[0] : null;

        if (plot.Kind is ChartPlotKind.Pie or ChartPlotKind.OfPie || first is { VariesByPoint: true })
            return PointEntries(plot, first);

        List<LegendEntry> entries = [];

        // One plotter after another, each putting its own entries in its own order.
        // (VSeriesPlotter::createLegendEntries builds one list and VLegend appends them.)
        List<LegendEntry> group = [];
        ChartSeries? before = null;

        foreach (ChartSeries series in plot.Series)
        {
            if (before is not null
                && (before.Kind != series.Kind || before.AxisIndex != series.AxisIndex
                                               || before.Group != series.Group))
            {
                entries.AddRange(group);
                group.Clear();
            }

            before = series;

            List<LegendEntry> own = SeriesEntries(plot, series);
            if (plot.ListsFirst(series)) group.InsertRange(0, own);
            else group.AddRange(own);
        }

        entries.AddRange(group);
        return entries;
    }

    private static List<LegendEntry> PointEntries(ChartPlot plot, ChartSeries? series)
    {
        List<LegendEntry> entries = [];
        int points = Math.Max(plot.Categories.Count, series?.Values.Count ?? 0);
        bool generated = plot.Categories.Count == 0;

        for (int at = 0; at < points; at++)
        {
            if (series?.PointsNotInLegend is { } hidden && at < hidden.Count && hidden[at]) continue;

            string? stated = generated
                ? (at + 1).ToString(CultureInfo.InvariantCulture)
                : at < plot.Categories.Count
                    ? ChartDataLabel.WriteCategory(plot.Categories[at], plot.CategoryFormat)
                    : null;

            if (stated is not { Length: > 0 }) continue;

            (Colour? line, Length width) = series?.LineAt(at) ?? default;
            entries.Add(new LegendEntry(
                stated, series?.FillAt(at), line, width, IsLine: false, Dash: null));
        }

        return entries;
    }

    /// <summary>One series' own entry, and one for each of its trendlines.</summary>
    private static List<LegendEntry> SeriesEntries(ChartPlot plot, ChartSeries series)
    {
        if (!series.InLegend) return [];
        if (series.Name is not { Length: > 0 } name) return [];

        // A series with no plotter keys itself with UnsupportedChart's LegendSymbolStyle::Circle:
        // a filled circle as wide as the key is high, in the series' own colour.
        if (series.IsUnsupported)
        {
            return
            [
                new LegendEntry(
                    name, series.Fill ?? series.Line, null, Length.Zero, IsLine: false,
                    Dash: null, IsCircle: true),
            ];
        }

        List<LegendEntry> entries =
        [
            DrawsSymbolKey(plot, series)
                ? new LegendEntry(
                    name, series.MarkerFill ?? series.Line ?? series.Fill, null, Length.Zero,
                    IsLine: true, Dash: null, Marker: series.Marker, MarkerSize: series.MarkerSize)
                : new LegendEntry(
                    name, series.Fill, series.Line, series.LineWidth,
                    DrawsLineKey(plot, series), series.DashPattern, series.LineCap,
                    series.Marker, series.MarkerSize),
        ];

        foreach (ChartTrendline trendline in series.Trendlines ?? [])
        {
            if (!trendline.InLegend) continue;

            entries.Add(new LegendEntry(
                trendline.NameFor(name), null,
                trendline.Line ?? series.Line ?? series.Fill ?? Colour.Black,
                trendline.LineWidth, IsLine: true, trendline.DashPattern, trendline.LineCap));
        }

        return entries;
    }

    /// <summary>
    /// Whether a series' legend key is a line sample rather than a filled box.
    /// </summary>
    /// <remarks>
    /// <c>VSeriesPlotter::createLegendEntries</c> asks the plotter for its key shape, and a line,
    /// scatter or radar plotter answers <c>LegendSymbolStyle::Line</c> where a bar, area or pie
    /// plotter answers <c>LegendSymbolStyle::Box</c>
    /// (<c>chart2/source/view/charttypes/*Chart.cxx</c>'s <c>getLegendSymbolStyle</c>). It is the
    /// same test <see cref="LineKeyWidth"/> makes to size the key.
    /// </remarks>
    private static bool DrawsLineKey(ChartPlot plot, ChartSeries series)
        => IsLineLike(plot, series) && series.HasLine && series.Line is not null;

    /// <summary>
    /// Whether a series' legend key is its symbol and nothing else: a plotter of lines whose line
    /// is turned off, as every plain scatter chart's is.
    /// </summary>
    private static bool DrawsSymbolKey(ChartPlot plot, ChartSeries series)
        => IsLineLike(plot, series) && !series.HasLine;

    private static bool IsLineLike(ChartPlot plot, ChartSeries series)
        // UnsupportedChart answers LegendSymbolStyle::Circle, and its key is square.
        => !series.IsUnsupported
           && (series.Kind ?? plot.Kind) is
               ChartPlotKind.Line or ChartPlotKind.Scatter or ChartPlotKind.Radar;

    /// <summary>
    /// The flat width a legend key takes when anything it stands for draws a line.
    /// </summary>
    /// <remarks>
    /// 1600 hundredths of a millimetre where a line is dashed and 800 where it is solid, and the
    /// widest wins: the key is one size for the whole legend, so one dotted series among four
    /// widens every row's key. <c>getPreferredLegendKeyAspectRatio</c>'s own two constants, which
    /// count a trendline as a line of its series'.
    /// </remarks>
    private static Length LineKeyWidth(ChartPlot plot)
    {
        Length width = Length.Zero;

        foreach (ChartSeries series in plot.Series)
        {
            if (DrawsLineKey(plot, series)) width = Larger(width, KeyFor(series.DashPattern));

            foreach (ChartTrendline trendline in series.Trendlines ?? [])
                width = Larger(width, KeyFor(trendline.DashPattern));
        }

        return width;

        static Length KeyFor(IReadOnlyList<Length>? dash)
            => Length.FromMm100(dash is { Count: > 0 } ? 1600 : 800);
    }
}
