using System.Xml.Linq;
using XRay.Office.Core.Charts;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;

namespace XRay.Office.Ooxml.DrawingML;

/// <summary>
/// What a chart part says about one point, one label or the legend rather than about the whole
/// chart.
/// </summary>
public static partial class DrawingChartPlot
{
    /// <summary>
    /// What each <c>c:dPt</c> of a series states, or null when none states anything.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A point's <c>c:spPr</c> replaces the series' (<c>DataPointConverter::convertFromModel</c>,
    /// <c>oox/source/drawingml/chart/seriesconverter.cxx</c>), so an <c>a:ln</c> it leaves out is
    /// the automatic outline and not the series'. An <c>a:noFill</c> is a slice that is not there:
    /// the usual way to draw half a doughnut is a second point of the same size without a fill.
    /// </para>
    /// <para>
    /// An <c>a:ln</c> with a colour and no width is a hairline here where the same element on a
    /// series is 0.35 mm, which is measured on a pie of 26.8.4.1 and not read from the source.
    /// </para>
    /// </remarks>
    private static ChartPointStyle?[]? PointStylesOf(
        XElement series, int count, DrawingTheme? theme, Colour? autoLine, Length autoWidth)
    {
        ChartPointStyle?[]? styles = null;

        foreach (XElement point in Children(series, "dPt"))
        {
            int index = Drawing.Number(Child(point, "idx"), "val") ?? -1;
            if (index < 0 || index >= Math.Max(count, MaxPointCount)) continue;

            styles ??= new ChartPointStyle?[Math.Max(count, index + 1)];
            if (index >= styles.Length) continue;

            double? explosion = Child(point, "explosion") is { } stated
                ? Percentage(stated)
                : null;

            ChartPointMarker? marker = PointMarkerOf(point, theme);

            if (Child(point, "spPr") is not { } properties)
            {
                if (explosion is not null || marker is not null)
                    styles[index] = new ChartPointStyle(Explosion: explosion) { Marker = marker };
                continue;
            }

            Colour? fill = SuppressesFill(properties) ? null : FillOf(properties, theme);
            bool outlined = Drawing.Child(properties, "ln") is not null;

            styles[index] = new ChartPointStyle(
                StatesFill: fill is not null || SuppressesFill(properties),
                Fill: fill,
                StatesLine: true,
                Line: SuppressesLine(properties)
                    ? null
                    : LineOf(properties, theme) ?? autoLine,
                LineWidth: outlined ? StatedLineWidth(properties) ?? Length.Zero : autoWidth,
                Explosion: explosion)
            {
                Marker = marker,
            };
        }

        return styles;
    }

    /// <summary>A point's own <c>c:marker</c>, or null when it states none.</summary>
    /// <remarks>
    /// Each part it leaves out is the series'. A picture for a symbol is not drawn as one, and
    /// the series' symbol marks the point instead.
    /// </remarks>
    private static ChartPointMarker? PointMarkerOf(XElement point, DrawingTheme? theme)
    {
        if (Child(point, "marker") is not { } marker) return null;

        return new ChartPointMarker(
            Value(Child(marker, "symbol")) is { } symbol and not ("picture" or "auto")
                ? SymbolOf(symbol)
                : null,
            Child(marker, "size") is null ? null : MarkerSizeOf(point),
            MarkerFillOf(point, theme),
            LineOf(MarkerProperties(point), theme));
    }

    /// <summary>A whole-number percentage as a fraction, bounded so that it can be drawn.</summary>
    private static double Percentage(XElement? element)
        => Math.Clamp(Drawing.Number(element, "val") ?? 0, 0, 400) / 100.0;

    /// <summary>
    /// Where a pie's first slice starts, in degrees clockwise from the top.
    /// </summary>
    /// <remarks>
    /// <c>TypeGroupConverter::convertPieRotation</c>: a flat pie states <c>c:firstSliceAng</c> and
    /// a solid one is turned with the view, by <c>c:view3D/c:rotY</c>.
    /// </remarks>
    private static double FirstSliceAngleOf(XElement? chart, XElement group)
        => group.Name.LocalName == "pie3DChart"
            ? Bounded(Child(Child(chart, "view3D"), "rotY"))
            : Bounded(Child(group, "firstSliceAng"));

    private static double Bounded(XElement? degrees)
        => Real(degrees) is { } value && double.IsFinite(value) ? value % 360.0 : 0.0;

    /// <summary>
    /// What a label's own text properties say, or an empty face when it has none.
    /// </summary>
    /// <remarks>
    /// The label's own children only. A series' <c>c:dLbls</c> holds one <c>c:dLbl</c> per point
    /// that was formatted on its own, each with a <c>c:txPr</c>, so a search downwards would give
    /// the whole series the size of the one label someone enlarged.
    /// </remarks>
    private static ChartLabelFace LabelFaceOf(XElement labels, DrawingTheme? theme)
    {
        XElement? rich = Child(Child(labels, "tx"), "rich");
        XElement? plain = Child(labels, "txPr");

        return new ChartLabelFace(
            SizeOf(rich) ?? SizeOf(plain),
            BoldOf(rich) ?? BoldOf(plain),
            ColourOf(rich, theme) ?? ColourOf(plain, theme),
            LiteralFamily(rich) ?? LiteralFamily(plain));
    }

    /// <summary>The box a label states, or null when it says nothing about one.</summary>
    private static ChartLabelFrame? FrameOf(XElement? parent, DrawingTheme? theme)
        => Child(parent, "spPr") is { } properties
            ? new ChartLabelFrame(
                SuppressesFill(properties) ? null : FillOf(properties, theme),
                LineOf(properties, theme),
                StatedLineWidth(properties) ?? Length.Zero)
            : null;

    /// <summary>How far a label was dragged, as fractions of the chart.</summary>
    private static (double X, double Y)? LabelOffsetOf(XElement label)
    {
        if (Child(Child(label, "layout"), "manualLayout") is not { } manual) return null;

        double x = Fraction(Child(manual, "x"), -1.0) ?? 0.0;
        double y = Fraction(Child(manual, "y"), -1.0) ?? 0.0;

        return x == 0.0 && y == 0.0 ? null : (x, y);
    }

    /// <summary>A number a layout states, brought between a lowest value and one.</summary>
    private static double? Fraction(XElement? element, double lowest = 0.0)
        => Real(element) is { } value && double.IsFinite(value)
            ? Math.Clamp(value, lowest, 1.0)
            : null;

    /// <summary>
    /// The corner a <c>c:manualLayout</c> puts something's top left at, or null when it does not
    /// place it.
    /// </summary>
    /// <remarks>
    /// <c>LayoutConverter::convertFromModel</c>: only a position whose two modes are both
    /// <c>edge</c> is one. The other mode, which is also the default, is an offset from where the
    /// thing would stand, and neither a legend nor a title is moved by it.
    /// </remarks>
    private static (double X, double Y)? CornerOf(XElement? placed)
    {
        XElement? manual = Child(Child(placed, "layout"), "manualLayout");
        if (Value(Child(manual, "xMode")) != "edge" || Value(Child(manual, "yMode")) != "edge")
            return null;

        return Real(Child(manual, "x")) is >= 0.0 && Real(Child(manual, "y")) is >= 0.0
               && Fraction(Child(manual, "x")) is { } x && Fraction(Child(manual, "y")) is { } y
            ? (x, y)
            : null;
    }

    /// <summary>Where <c>c:legend/c:layout</c> puts the legend, or null.</summary>
    private static ChartLegendPlacement? LegendPlacementOf(XElement? legend)
    {
        if (CornerOf(legend) is not { } corner) return null;

        XElement? manual = Child(Child(legend, "layout"), "manualLayout");
        double width = Extent("w", "wMode", corner.X);
        double height = Extent("h", "hMode", corner.Y);

        return new ChartLegendPlacement(
            corner, width > 0.0 && height > 0.0 ? (width, height) : null);

        // lclCalcRelSize: an extent stated as an edge is where the far side goes.
        double Extent(string name, string mode, double from)
        {
            double stated = Fraction(Child(manual, name)) ?? 0.0;
            if (Value(Child(manual, mode)) == "edge") stated -= from;
            return Math.Clamp(stated, 0.0, 1.0 - from);
        }
    }

    /// <summary>
    /// Takes the entries the file deletes out of the legend.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>LegendConverter::legendEntriesFormatting</c>
    /// (<c>oox/source/drawingml/chart/titleconverter.cxx</c>). <c>c:legendEntry/c:idx</c> counts
    /// the legend's entries, not the series: one per series, group after group in the order of the
    /// part, backwards within a group of horizontal bars, and one per point where the legend lists
    /// points.
    /// </para>
    /// <para>
    /// The trendlines follow all of the series. LibreOffice numbers nothing after the series and
    /// so cannot delete a trendline's entry; the format counts them, and Excel's own
    /// "Linear (Sales)" is the entry people most often delete.
    /// </para>
    /// </remarks>
    private static void HideDeletedEntries(
        XElement? legend, List<ChartSeries> series, List<int> groupSizes, bool swapped)
    {
        HashSet<int> deleted = [];
        foreach (XElement entry in Children(legend, "legendEntry"))
        {
            if (Flag(entry, "delete") == true
                && Drawing.Number(Child(entry, "idx"), "val") is { } index and >= 0)
            {
                deleted.Add(index);
            }
        }

        if (deleted.Count == 0) return;

        int start = 0;
        int next = 0;

        foreach (int size in groupSizes)
        {
            for (int step = 0; step < size; step++)
            {
                int at = start + (swapped ? size - 1 - step : step);
                ChartSeries one = series[at];

                if (one.VariesByPoint || one.Kind is ChartPlotKind.Pie or ChartPlotKind.OfPie)
                {
                    bool[] hidden = new bool[one.Values.Count];
                    for (int point = 0; point < hidden.Length; point++)
                        hidden[point] = deleted.Contains(next++);

                    if (hidden.AsSpan().Contains(true))
                        series[at] = one with { PointsNotInLegend = hidden };
                }
                else if (deleted.Contains(next++))
                {
                    series[at] = one with { InLegend = false };
                }
            }

            start += size;
        }

        for (int at = 0; at < series.Count; at++)
        {
            if (series[at].Trendlines is not { Count: > 0 } trendlines) continue;

            series[at] = series[at] with
            {
                Trendlines =
                [
                    .. trendlines.Select(one => deleted.Contains(next++)
                        ? one with { InLegend = false }
                        : one),
                ],
            };
        }
    }
}
