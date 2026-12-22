namespace XRay.Office.Core.Charts;

/// <summary>What one type group states about the way its own series are put together.</summary>
/// <param name="IsStacked">Whether the group's series are stacked, percent stacking included.</param>
/// <param name="IsPercentStacked">Whether the stack is of shares rather than of values.</param>
/// <param name="GapWidth">The room between categories, in percent of a bar's width.</param>
/// <param name="Overlap">How far neighbouring bars overlap, in percent of a bar's width.</param>
/// <remarks>
/// <para>
/// All four belong to the type group and not to the chart: <c>c:grouping</c>, <c>c:gapWidth</c> and
/// <c>c:overlap</c> are children of <c>c:barChart</c> and its siblings, and a BIFF
/// <c>CHBAR</c>/<c>CHLINE</c>/<c>CHAREA</c> record sits inside its own <c>CHTYPEGROUP</c>. chart2 keeps
/// it that way: <c>TypeGroupConverter::insertDataSeries</c>
/// (<c>oox/source/drawingml/chart/typegroupconverter.cxx</c>) sets <c>StackingDirection</c> on each
/// series from its own group, and <c>VSeriesPlotter</c> sums within one plotter only.
/// </para>
/// <para>
/// A combination chart is what tells the two apart. A waterfall is written as stacked columns with
/// unstacked lines over them, and taking the columns' stacking for the whole plot adds the lines on
/// top of the stack when the value axis is ranged: its axis then runs to about twice its data.
/// </para>
/// </remarks>
public sealed record ChartSeriesGroup(
    bool IsStacked = false,
    bool IsPercentStacked = false,
    double GapWidth = 100.0,
    double Overlap = 0.0);

public sealed partial record ChartSeries
{
    /// <summary>
    /// The type group this series belongs to, or null when the chart states one answer for all of
    /// its series, which is then <see cref="ChartPlot.IsStacked"/> and its neighbours.
    /// </summary>
    public ChartSeriesGroup? Group { get; init; }
}

public sealed partial record ChartPlot
{
    /// <summary>
    /// Whether the series on the secondary value axis are measured against the primary one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>A secondary axis that was deleted is not a hidden scale, it is no scale.</strong>
    /// Excel plots the group on the axis that is left, and says so in its own interface: hiding
    /// the axis and keeping its scale is done with <c>c:tickLblPos val="none"</c>. The timeline
    /// templates depend on it. Their milestones are columns on a deleted secondary axis, their
    /// dates a line of zeros on the primary one, and the drop lines meet the dates only when both
    /// have the same zero.
    /// </para>
    /// <para>
    /// LibreOffice keeps the two scales apart (<c>AxisConverter::convertFromModel</c> only sets
    /// <c>Show</c>), so this is the file's meaning and not the reference's.
    /// </para>
    /// </remarks>
    public bool SecondarySharesPrimary { get; init; }

    /// <summary>
    /// The scale of a scatter group's own X axis, or null when it has none or it was deleted and
    /// the group lies on the chart's own horizontal axis.
    /// </summary>
    public ChartScaleRequest? SecondaryDomainScale { get; init; }

    /// <summary>Whether one series is placed by two numbers of its own.</summary>
    internal bool IsXY(ChartSeries series)
        => (series.Kind ?? Kind) is ChartPlotKind.Scatter or ChartPlotKind.Bubble;

    /// <summary>
    /// This plot restricted to <paramref name="series"/>, with the stacking and bar spacing their
    /// type group states.
    /// </summary>
    /// <param name="series">Series of one kind on one value axis, which is one plotter's worth.</param>
    internal ChartPlot Only(IReadOnlyList<ChartSeries> series)
        => series.Count > 0 && IsXY(series[0])
            // Points placed by two numbers of their own never stand on one another, whatever the
            // bars beside them do.
            ? this with { Series = series, IsStacked = false, IsPercentStacked = false }
            : series.Count > 0 && series[0].Group is { } group
            ? this with
            {
                Series = series,
                IsStacked = group.IsStacked,
                IsPercentStacked = group.IsPercentStacked,
                GapWidth = group.GapWidth,
                Overlap = group.Overlap,
            }
            : this with { Series = series };

    /// <summary>
    /// The plot cut into what chart2 gives one plotter each: the series of one kind on one axis.
    /// </summary>
    /// <param name="axis">Which value axis, or −1 for every series.</param>
    internal IEnumerable<ChartPlot> Plotters(int axis)
    {
        List<(ChartPlotKind Kind, int Axis, List<ChartSeries> Series)> groups = [];

        foreach (ChartSeries series in Series)
        {
            if (axis >= 0 && series.AxisIndex != axis) continue;

            ChartPlotKind kind = series.Kind ?? Kind;
            int at = groups.FindIndex(one => one.Kind == kind && one.Axis == series.AxisIndex);

            if (at < 0) groups.Add((kind, series.AxisIndex, [series]));
            else groups[at].Series.Add(series);
        }

        foreach ((_, _, List<ChartSeries> members) in groups) yield return Only(members);
    }

    /// <summary>
    /// Whether one value axis counts shares, which its <em>first</em> type group decides
    /// (<c>AxisConverter::convertFromModel</c> asks <c>rTypeGroups.front()</c>).
    /// </summary>
    internal bool IsPercentAxis(int axis)
    {
        foreach (ChartSeries series in Series)
            if (series.AxisIndex == axis) return series.Group?.IsPercentStacked ?? IsPercentStacked;

        return IsPercentStacked;
    }

    /// <summary>
    /// Whether the axis along the plot counts numbers rather than categories, which the
    /// <em>first</em> type group decides for the whole chart.
    /// </summary>
    /// <remarks>
    /// <c>AxesSetConverter::convertFromModel</c> creates the coordinate system from
    /// <c>maTypeGroups.front()</c> and hangs every other group on it, so a scatter group after
    /// columns lies on their category axis. Giving the chart a numeric axis because one of its
    /// groups could use one loses the category labels of the others.
    /// </remarks>
    internal bool HasDomainAxis
    {
        get
        {
            foreach (ChartSeries series in Series)
            {
                if (series.AxisIndex == 0)
                    return (series.Kind ?? Kind) is ChartPlotKind.Scatter or ChartPlotKind.Bubble;
            }

            return Kind is ChartPlotKind.Scatter or ChartPlotKind.Bubble;
        }
    }
}
