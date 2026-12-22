using XRay.Office.Core.Charts;
using XRay.Office.Core.Graphics;
using Shouldly;
using static XRay.Office.Spreadsheets.Tests.BiffChartFixture;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>
/// The parts of a BIFF chart that hang off a series: its error bars and trendlines, which are
/// written as series of their own, its points' own formats, and its place in the legend.
/// </summary>
public class XlsChartSeriesChildTests
{
    private const ushort ChSeriesParent = 0x104A;
    private const ushort ChSeriesTrendline = 0x104B;
    private const ushort ChSeriesErrorBar = 0x105B;
    private const ushort ChPieFormat = 0x100B;
    private const ushort ChLegendException = 0x1043;
    private const ushort ChArea = 0x101A;

    private static byte[] Real(double value) => BitConverter.GetBytes(value);

    /// <summary>A chart of the series given, in one type group.</summary>
    private static ChartPlot Of(byte[] type, byte[][] series, params byte[][] more) => Chart(
        Substream(
        [
            .. series.SelectMany(one => one),
            .. Group(ChAxesSet, new byte[18], Group(ChTypeGroup, new byte[20], [type, .. more])),
        ]),
        withData: true);

    private static byte[] Bars(ushort flags = 0)
        => Record(ChBar, [.. Word(0), .. Word(150), .. Word(flags)]);

    private static byte[] Series(params byte[][] children)
        => Group(ChSeries, new byte[8], [SeriesAreaLink(), .. children]);

    /// <summary>A <c>CHDATAFORMAT</c> about one point, or about the series when it says 0xFFFF.</summary>
    private static byte[] Format(ushort point, params byte[][] children)
        => Group(ChDataFormat, [.. Word(point), .. Word(0), .. Word(0), .. Word(0)], children);

    [Fact]
    public void ErrorBarsBelongToTheirParentAndAreNotPlotted()
    {
        ChartPlot plot = Of(Bars(),
        [
            Series(),
            Series(
                Record(ChSeriesParent, Word(1)),
                Record(ChSeriesErrorBar, [4, 1, 1, 0, .. Real(25.0), .. Word(0)])),
        ]);

        ChartErrorBars bars = plot.Series.ShouldHaveSingleItem().ErrorBars!.ShouldHaveSingleItem();

        bars.Source.ShouldBe(ChartErrorSource.Percentage);
        bars.Value.ShouldBe(25.0);
        bars.AlongX.ShouldBeFalse();
        bars.ShowsPlus.ShouldBeFalse();
        bars.ShowsMinus.ShouldBeTrue();
        bars.HasCaps.ShouldBeTrue();
    }

    [Fact]
    public void ATrendlineBelongsToItsParentAndIsNotPlotted()
    {
        ChartPlot plot = Of(Bars(),
        [
            Series(),
            Series(
                Record(ChSeriesParent, Word(1)),
                Record(ChSeriesTrendline,
                    [0, 3, .. Real(double.NaN), 1, 0, .. Real(2.0), .. Real(0.0)])),
        ]);

        ChartTrendline line = plot.Series.ShouldHaveSingleItem().Trendlines!.ShouldHaveSingleItem();

        line.Kind.ShouldBe(ChartTrendlineKind.Polynomial);
        line.Order.ShouldBe(3);
        line.Intercept.ShouldBeNull();
        line.ShowEquation.ShouldBeTrue();
        line.Forward.ShouldBe(2.0);
    }

    /// <summary>A parent that does not exist leaves the bars with nobody, and nothing breaks.</summary>
    [Fact]
    public void AnErrorBarNamingNoSeriesIsDropped()
    {
        ChartPlot plot = Of(Bars(),
        [
            Series(),
            Series(
                Record(ChSeriesParent, Word(900)),
                Record(ChSeriesErrorBar, [3, 2, 1, 0, .. Real(1.0), .. Word(0)])),
        ]);

        plot.Series.ShouldHaveSingleItem().ErrorBars.ShouldBeNull();
    }

    [Theory]
    [InlineData((ushort)0x0002, true, false)]
    [InlineData((ushort)0x0006, true, true)]
    [InlineData((ushort)0x0000, false, false)]
    public void ColumnsSayWhetherTheyAreStackedAndByShares(ushort flags, bool stacked, bool shares)
    {
        ChartSeriesGroup group = Of(Bars(flags), [Series()]).Series[0].Group!;

        group.IsStacked.ShouldBe(stacked);
        group.IsPercentStacked.ShouldBe(shares);
    }

    [Fact]
    public void APieKeepsItsAngleAndTheSliceItPullsOut()
    {
        ChartPlot plot = Of(
            Record(ChPie, [.. Word(75), .. Word(0), .. Word(0)]),
            [
                Series(
                    Format(0xFFFF, Record(ChPieFormat, Word(10))),
                    Format(1, Record(ChPieFormat, Word(30)))),
            ]);

        plot.FirstSliceAngle.ShouldBe(75.0);
        plot.Series[0].ExplosionAt(0).ShouldBe(0.10, 1e-9);
        plot.Series[0].ExplosionAt(1).ShouldBe(0.30, 1e-9);
    }

    /// <summary>One point's fill does not become the series', which is what it used to do.</summary>
    [Fact]
    public void APointsOwnFormatLeavesTheSeriesAlone()
    {
        ChartSeries series = Of(Bars(),
        [
            Series(
                Format(0xFFFF, AreaFormat(10)),
                Format(1, AreaFormat(11), LineFormat(12))),
        ]).Series[0];

        ChartPointStyle point = series.PointStyles![1]!.Value;

        series.Fill.ShouldNotBeNull();
        point.StatesFill.ShouldBeTrue();
        point.Fill.ShouldNotBeNull();
        point.Fill.ShouldNotBe(series.Fill);
        point.StatesLine.ShouldBeTrue();
        series.PointStyles[0].ShouldBeNull();
    }

    [Fact]
    public void ADeletedLegendEntryHidesItsSeries()
    {
        ChartPlot plot = Of(Bars(),
        [
            Series(),
            Series(Group(ChLegendException, [.. Word(0xFFFF), .. Word(1)])),
        ]);

        plot.Series.Select(series => series.InLegend).ShouldBe([true, false]);
    }

    [Theory]
    [InlineData((byte)0, ChartLegendPosition.Bottom)]
    [InlineData((byte)2, ChartLegendPosition.Top)]
    [InlineData((byte)3, ChartLegendPosition.Right)]
    [InlineData((byte)4, ChartLegendPosition.Left)]
    public void ADockedLegendStandsOnItsSide(byte dock, ChartLegendPosition side)
    {
        ChartPlot plot = Of(Bars(), [Series()], Group(ChLegend, [.. new byte[16], dock, 1, .. Word(0)]));

        plot.Legend.ShouldBe(side);
        plot.LegendPlacement.ShouldBeNull();

        // Automatic is a white box in a black hairline.
        plot.LegendFrame!.Value.Fill.ShouldBe(Colour.White);
        plot.LegendFrame!.Value.Line.ShouldBe(Colour.Black);
    }

    [Fact]
    public void AnUndockedLegendStandsAtItsStatedCorner()
    {
        ChartPlot plot = Of(Bars(), [Series()], Group(
            ChLegend, [.. new byte[16], 7, 1, .. Word(0)],
            Record(ChFramePos,
            [
                .. Word(5), .. Word(2), .. Dword(1000), .. Dword(2000), .. Dword(0), .. Dword(0),
            ])));

        plot.LegendPlacement!.Value.Position.ShouldBe((0.25, 0.5));
    }

    /// <summary>BIFF areas are painted first to last, so the last one stays visible.</summary>
    [Fact]
    public void AreasAreInFileOrder()
        => Of(Record(ChArea, Word(0)), [Series()]).AreasInFileOrder.ShouldBeTrue();
}
