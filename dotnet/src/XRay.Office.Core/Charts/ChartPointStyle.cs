using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;

namespace XRay.Office.Core.Charts;

/// <summary>
/// The formatting one data point states for itself — OOXML's <c>c:dPt</c>.
/// </summary>
/// <remarks>
/// <para>
/// <strong>A point's frame replaces its series', it does not amend it.</strong> A <c>c:dPt</c>
/// carrying a <c>c:spPr</c> is formatted from that element alone
/// (<c>DataPointConverter::convertFromModel</c>,
/// <c>oox/source/drawingml/chart/seriesconverter.cxx</c>), so an <c>a:ln</c> it leaves out is the
/// automatic outline and not the series', and an <c>a:noFill</c> is a hole in the chart rather than
/// a request for the series' colour. <see cref="StatesFill"/> and <see cref="StatesLine"/> are what
/// keep "none" and "not said" apart, which a nullable colour on its own cannot.
/// </para>
/// </remarks>
/// <param name="StatesFill">Whether <paramref name="Fill"/> is the point's answer.</param>
/// <param name="Fill">The fill, or null for none.</param>
/// <param name="StatesLine">Whether <paramref name="Line"/> is the point's answer.</param>
/// <param name="Line">The outline's colour, or null for none.</param>
/// <param name="LineWidth">The outline's width.</param>
/// <param name="Explosion">
/// How far a pie's slice is pulled out, as a fraction of its radius, or null when the point does
/// not say and takes <see cref="ChartSeries.Explosion"/>.
/// </param>
public readonly record struct ChartPointStyle(
    bool StatesFill = false,
    Colour? Fill = null,
    bool StatesLine = false,
    Colour? Line = null,
    Length LineWidth = default,
    double? Explosion = null)
{
    /// <summary>What the point says about its own symbol, or null when it takes the series'.</summary>
    public ChartPointMarker? Marker { get; init; }
}

/// <summary>One data point's own symbol, where it differs from its series'.</summary>
/// <param name="Symbol">The symbol, or null for the series'.</param>
/// <param name="Size">Its size, or null for the series'.</param>
/// <param name="Fill">Its fill, or null for the series'.</param>
/// <param name="Line">Its outline, or null for the series'.</param>
public readonly record struct ChartPointMarker(
    ChartMarker? Symbol = null, Length? Size = null, Colour? Fill = null, Colour? Line = null);

public sealed partial record ChartSeries
{
    /// <summary>What each point states about itself, or null when none does.</summary>
    public IReadOnlyList<ChartPointStyle?>? PointStyles { get; init; }

    /// <summary>
    /// How far every slice of a pie is pulled out, as a fraction of its radius.
    /// </summary>
    public double Explosion { get; init; }

    /// <summary>What one point says about its own symbol; empty when it says nothing.</summary>
    /// <param name="index">The point's zero-based index.</param>
    internal ChartPointMarker MarkerAt(int index) => StyleAt(index)?.Marker ?? default;

    /// <summary>The formatting one point states, or null.</summary>
    /// <param name="index">The point's index.</param>
    private ChartPointStyle? StyleAt(int index)
        => PointStyles is { } styles && index >= 0 && index < styles.Count ? styles[index] : null;

    /// <summary>The outline one point is drawn with: its own when it states one.</summary>
    /// <param name="index">The point's index.</param>
    public (Colour? Line, Length Width) LineAt(int index)
        => StyleAt(index) is { StatesLine: true } own ? (own.Line, own.LineWidth) : (Line, LineWidth);

    /// <summary>Whether one point says it has no fill, which is not the same as saying nothing.</summary>
    /// <param name="index">The point's index.</param>
    internal bool StatesNoFillAt(int index)
        => StyleAt(index) is { StatesFill: true, Fill: null };

    /// <summary>How far one slice is pulled out, between nothing and a whole radius.</summary>
    /// <param name="index">The slice's index.</param>
    public double ExplosionAt(int index)
    {
        double stated = StyleAt(index)?.Explosion ?? Explosion;
        return double.IsFinite(stated) ? Math.Clamp(stated, 0.0, 1.0) : 0.0;
    }

    /// <summary>
    /// The furthest any slice is pulled out, which is what the whole pie is shrunk by.
    /// </summary>
    /// <remarks><c>PieChart::getMaxOffset</c>: the pie keeps its place and gives up radius.</remarks>
    internal double GreatestExplosion()
    {
        double greatest = double.IsFinite(Explosion) ? Math.Clamp(Explosion, 0.0, 1.0) : 0.0;

        for (int at = 0; at < (PointStyles?.Count ?? 0); at++)
            greatest = Math.Max(greatest, ExplosionAt(at));

        return greatest;
    }
}

public sealed partial record ChartPlot
{
    /// <summary>
    /// Whether unstacked areas are painted in the order the file lists them, so that a later
    /// series lies in front of an earlier one.
    /// </summary>
    /// <remarks>
    /// Excel paints them so. The reference's binary filter gets there by reversing the series
    /// before the area plotter reverses them again (<c>mbReverseSeries</c>,
    /// <c>sc/source/filter/excel/xichart.cxx:2733</c>); its OOXML filter does not, and an OOXML
    /// chart keeps the reference's order.
    /// </remarks>
    public bool AreasInFileOrder { get; init; }

    /// <summary>
    /// Where a pie's first slice begins, in degrees clockwise from the top.
    /// </summary>
    /// <remarks>
    /// OOXML's <c>c:firstSliceAng</c>, or <c>c:view3D/c:rotY</c> on a solid pie. The slices follow
    /// clockwise from there.
    /// </remarks>
    public double FirstSliceAngle { get; init; }

    /// <summary>
    /// The first slice's angle the way the arcs are drawn: degrees anticlockwise from the right.
    /// </summary>
    internal double PieStartDegrees
        => double.IsFinite(FirstSliceAngle) ? 90.0 - (FirstSliceAngle % 360.0) : 90.0;
}
