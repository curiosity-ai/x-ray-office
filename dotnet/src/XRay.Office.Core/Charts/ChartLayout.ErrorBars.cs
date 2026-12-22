using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;

namespace XRay.Office.Core.Charts;

public static partial class ChartLayout
{
    /// <summary>
    /// The length of an error bar's cross line: <c>lcl_AddErrorBottomLine</c>'s
    /// <c>fFixedWidth = 200</c>, in hundredths of a millimetre, whatever the chart's size.
    /// </summary>
    private static readonly Length ErrorCapLength = Length.FromMm100(200);

    /// <summary>The error bars of one series.</summary>
    /// <param name="plot">The plotter's own plot.</param>
    /// <param name="series">The series they belong to.</param>
    /// <param name="points">
    /// Each drawn point: how far across the plot it stands, the level it is drawn at — a stacked
    /// point's is the top of its stack — and its index.
    /// </param>
    /// <param name="area">The plot area, which the bars are cut to.</param>
    /// <param name="scale">The value axis' scale.</param>
    /// <param name="domain">The X axis' scale, when that axis counts numbers.</param>
    /// <param name="categories">How many categories the axis has.</param>
    /// <param name="columns">Whether values run upwards.</param>
    /// <param name="shapes">What the bars are added to.</param>
    /// <remarks>
    /// <para>
    /// <c>VSeriesPlotter::createErrorBar</c> (<c>VSeriesPlotter.cxx</c>:925-1080): one line from the
    /// negative end to the positive end through the point, each end cut to the axis, with a cross
    /// line at an end that was not cut. A standard deviation bar stands about the series' mean and
    /// not about its point.
    /// </para>
    /// <para>
    /// The cross line follows <c>c:noEndCap</c>. LibreOffice's importer leaves the element out
    /// (<c>ErrorBarConverter::convertFromModel</c> has "unsupported: noEndCap") and always draws one,
    /// which puts a tick on every bar of a chart that asks for none.
    /// </para>
    /// </remarks>
    private static void AddErrorBars(
        ChartPlot plot,
        ChartSeries series,
        List<(double Across, double Level, int Index)> points,
        DocRect area,
        ChartScaleResult scale,
        ChartScaleResult? domain,
        int categories,
        bool columns,
        List<ChartShape> shapes)
    {
        if (series.ErrorBars is not { Count: > 0 } sets || points.Count == 0) return;

        foreach (ChartErrorBars bars in sets)
        {
            if (!bars.HasLine) continue;

            IReadOnlyList<double?> values = bars.AlongX ? XValuesOf(series, categories) : series.Values;
            double? mean = bars.Source == ChartErrorSource.StandardDeviation
                ? ChartErrorBars.Statistics(values)?.Mean
                : null;

            // Every other source gives all the points one length, some of them out of the whole
            // series.
            (double? Plus, double? Minus)? common =
                bars.Source is ChartErrorSource.Percentage or ChartErrorSource.Custom
                    ? null
                    : bars.LengthsAt(values, 0);

            GraphicsPath path = new();

            foreach ((double across, double level, int index) in points)
            {
                (double? plus, double? minus) = common ?? bars.LengthsAt(values, index);
                if (plus is null && minus is null) continue;

                double centre;

                if (mean is { } about) centre = about;
                else if (!bars.AlongX) centre = level;
                else if (index < values.Count && values[index] is { } x) centre = x;
                else continue;

                double At(double value)
                    => bars.AlongX ? AcrossOf(plot, domain, value, categories) : scale.Fraction(value);

                double from = At(centre - (minus ?? 0.0));
                double to = At(centre + (plus ?? 0.0));
                if (!double.IsFinite(from) || !double.IsFinite(to)) continue;
                if (Math.Max(from, to) < 0.0 || Math.Min(from, to) > 1.0) continue;

                double other = bars.AlongX ? scale.Fraction(level) : across;
                if (other is < 0.0 or > 1.0) continue;

                double start = Math.Clamp(from, 0.0, 1.0);
                double end = Math.Clamp(to, 0.0, 1.0);

                DocPoint Place(double along) => bars.AlongX
                    ? Point(area, along, other, columns)
                    : Point(area, other, along, columns);

                DocPoint first = Place(start);
                DocPoint last = Place(end);

                if (start != end)
                {
                    path.MoveTo(first);
                    path.LineTo(last);
                }

                if (!bars.HasCaps) continue;

                bool upright = bars.AlongX != columns;
                if (minus is not null && start == from) Cap(path, first, upright);
                if (plus is not null && end == to) Cap(path, last, upright);
            }

            if (path.Commands.Count < 2) continue;

            shapes.Add(new ChartShape(
                path, null, bars.Line ?? Colour.Black, bars.LineWidth, bars.DashPattern, bars.LineCap));
        }
    }

    /// <summary>A cross line at one end of a bar that runs upright, or of one that lies flat.</summary>
    private static void Cap(GraphicsPath path, DocPoint at, bool upright)
    {
        Length half = ErrorCapLength / 2;
        path.MoveTo(upright ? new DocPoint(at.X - half, at.Y) : new DocPoint(at.X, at.Y - half));
        path.LineTo(upright ? new DocPoint(at.X + half, at.Y) : new DocPoint(at.X, at.Y + half));
    }
}
