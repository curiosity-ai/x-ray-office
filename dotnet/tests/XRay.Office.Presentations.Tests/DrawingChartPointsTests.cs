using System.Xml.Linq;
using XRay.Office.Core.Charts;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.Ooxml.DrawingML;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// What the drawing reader makes of the parts of a chart that belong to one group, one point or
/// one label: stacking, <c>c:errBars</c>, <c>c:dPt</c>, <c>c:legendEntry</c> and the text
/// properties of <c>c:dLbls</c>.
/// </summary>
public class DrawingChartPointsTests
{
    private const string C = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private const string RedFill = """<a:solidFill><a:srgbClr val="FF0000"/></a:solidFill>""";

    private static readonly Colour Red = Colour.FromRgb(0xFF0000);

    private static ChartPlot Read(string plotArea, string chart = "", string space = "")
        => DrawingChartPlot.Read(XElement.Parse(
               $"""
                <c:chartSpace xmlns:c="{C}" xmlns:a="{A}"><c:chart>
                  <c:plotArea>{plotArea}</c:plotArea>{chart}</c:chart>{space}</c:chartSpace>
                """))
           ?? throw new InvalidOperationException("the reader found nothing to draw");

    private static string Series(int index, string extra = "", params double[] values) =>
        $"""
         <c:ser><c:idx val="{index}"/><c:order val="{index}"/>
           <c:tx><c:strRef><c:strCache><c:pt idx="0"><c:v>s{index}</c:v></c:pt></c:strCache></c:strRef></c:tx>
           {extra}
           <c:val><c:numRef><c:numCache><c:ptCount val="{values.Length}"/>
             {string.Concat(values.Select((value, at) => $"<c:pt idx=\"{at}\"><c:v>{value}</c:v></c:pt>"))}
           </c:numCache></c:numRef></c:val></c:ser>
         """;

    private static string Axes(string secondary = "") =>
        """
        <c:catAx><c:axId val="1"/><c:crossAx val="2"/></c:catAx>
        <c:valAx><c:axId val="2"/><c:crossAx val="1"/></c:valAx>
        """ + secondary;

    private static string Bars(string series, string extra = "") =>
        $"<c:barChart><c:barDir val=\"col\"/>{extra}{series}<c:axId val=\"1\"/><c:axId val=\"2\"/></c:barChart>";

    [Fact]
    public void EachGroupKeepsItsOwnStacking()
    {
        ChartPlot plot = Read(
            Bars(Series(0, "", 1, 2), """<c:grouping val="stacked"/><c:gapWidth val="40"/>""")
            + $"<c:lineChart><c:grouping val=\"standard\"/>{Series(1, "", 3, 4)}<c:axId val=\"1\"/><c:axId val=\"2\"/></c:lineChart>"
            + Axes());

        plot.Series[0].Group!.IsStacked.ShouldBeTrue();
        plot.Series[0].Group!.GapWidth.ShouldBe(40.0);
        plot.Series[1].Group!.IsStacked.ShouldBeFalse();
        plot.ValueRange().Maximum.ShouldBe(4.0);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("0", false)]
    public void ADeletedSecondaryAxisLeavesItsSeriesOnThePrimary(string deleted, bool shares)
    {
        ChartPlot plot = Read(
            Bars(Series(0, "", 1, 2))
            + $"<c:lineChart>{Series(1, "", 3, 4)}<c:axId val=\"3\"/><c:axId val=\"4\"/></c:lineChart>"
            + Axes($"""
                    <c:catAx><c:axId val="3"/><c:delete val="1"/><c:crossAx val="4"/></c:catAx>
                    <c:valAx><c:axId val="4"/><c:delete val="{deleted}"/><c:crossAx val="3"/></c:valAx>
                    """));

        plot.Series[1].AxisIndex.ShouldBe(1);
        plot.SecondarySharesPrimary.ShouldBe(shares);
    }

    [Fact]
    public void ErrorBarsAreReadWithTheirSourceDirectionAndLine()
    {
        ChartErrorBars bars = Read(Bars(Series(0,
            $"""
             <c:errBars><c:errBarType val="minus"/><c:errValType val="percentage"/><c:noEndCap val="1"/>
               <c:val val="100"/><c:spPr><a:ln w="12700">{RedFill}<a:prstDash val="dash"/></a:ln></c:spPr></c:errBars>
             """, 1, 2)) + Axes()).Series[0].ErrorBars!.Single();

        bars.Source.ShouldBe(ChartErrorSource.Percentage);
        bars.Value.ShouldBe(100.0);
        bars.ShowsPlus.ShouldBeFalse();
        bars.ShowsMinus.ShouldBeTrue();
        bars.HasCaps.ShouldBeFalse();
        bars.Line.ShouldBe(Red);
        bars.LineWidth.Points.ShouldBe(1.0, 0.02);
        bars.DashPattern.ShouldNotBeNull();
    }

    [Fact]
    public void CustomErrorBarsKeepTheirCachedLengths()
    {
        ChartErrorBars bars = Read(Bars(Series(0,
            """
            <c:errBars><c:errBarType val="plus"/><c:errValType val="cust"/>
              <c:plus><c:numRef><c:numCache><c:ptCount val="2"/>
                <c:pt idx="0"><c:v>5</c:v></c:pt><c:pt idx="1"><c:v>7</c:v></c:pt></c:numCache></c:numRef></c:plus>
            </c:errBars>
            """, 1, 2)) + Axes()).Series[0].ErrorBars!.Single();

        bars.Source.ShouldBe(ChartErrorSource.Custom);
        bars.Plus.ShouldBe([5.0, 7.0]);
    }

    private static ChartPlot Pie(string extra, string group = "", string chart = "")
        => Read($"<c:pieChart>{Series(0, extra, 1, 2, 3)}{group}</c:pieChart>", chart);

    [Fact]
    public void APieKeepsItsAngleAndExplosions()
    {
        ChartPlot plot = Pie(
            """<c:explosion val="25"/><c:dPt><c:idx val="1"/><c:explosion val="40"/></c:dPt>""",
            """<c:firstSliceAng val="120"/>""");

        plot.FirstSliceAngle.ShouldBe(120.0);
        plot.Series[0].ExplosionAt(0).ShouldBe(0.25, 1e-9);
        plot.Series[0].ExplosionAt(1).ShouldBe(0.40, 1e-9);
    }

    [Fact]
    public void AHiddenSliceStatesNeitherFillNorLine()
    {
        ChartPointStyle hidden = Pie(
            "<c:dPt><c:idx val=\"1\"/><c:spPr><a:noFill/><a:ln><a:noFill/></a:ln></c:spPr></c:dPt>")
            .Series[0].PointStyles![1]!.Value;

        hidden.StatesFill.ShouldBeTrue();
        hidden.Fill.ShouldBeNull();
        hidden.StatesLine.ShouldBeTrue();
        hidden.Line.ShouldBeNull();
    }

    [Fact]
    public void APointKeepsItsOwnBorderAndMarker()
    {
        ChartPointStyle point = Read(
            $"""
             <c:lineChart>{Series(0,
                 $"""
                  <c:marker><c:symbol val="none"/></c:marker>
                  <c:dPt><c:idx val="0"/><c:marker><c:symbol val="diamond"/><c:size val="9"/>
                    <c:spPr>{RedFill}</c:spPr></c:marker><c:spPr><a:ln w="25400">{RedFill}</a:ln></c:spPr></c:dPt>
                  """, 1, 2)}<c:axId val="1"/><c:axId val="2"/></c:lineChart>
             """ + Axes()).Series[0].PointStyles![0]!.Value;

        point.Line.ShouldBe(Red);
        point.LineWidth.Points.ShouldBe(2.0, 0.02);
        point.Marker!.Value.Symbol.ShouldBe(ChartMarker.Diamond);
        point.Marker!.Value.Fill.ShouldBe(Red);
    }

    private const string TwoSeriesLegend =
        """
        <c:legend><c:legendPos val="r"/><c:legendEntry><c:idx val="1"/><c:delete val="1"/></c:legendEntry>
          <c:layout><c:manualLayout><c:xMode val="edge"/><c:yMode val="edge"/>
            <c:x val="0.1"/><c:y val="0.2"/><c:w val="0.3"/><c:h val="0.4"/></c:manualLayout></c:layout>
          <c:overlay val="1"/></c:legend>
        """;

    [Fact]
    public void ALegendKeepsItsCornerSizeAndDeletedEntries()
    {
        ChartPlot plot = Read(Bars(Series(0, "", 1, 2) + Series(1, "", 1, 2)) + Axes(), TwoSeriesLegend);

        plot.Series.Select(series => series.InLegend).ShouldBe([true, false]);
        plot.LegendOverlaps.ShouldBeTrue();
        plot.LegendPlacement!.Value.Position.ShouldBe((0.1, 0.2));
        plot.LegendPlacement!.Value.Size.ShouldBe((0.3, 0.4));
    }

    /// <summary>A pie's legend lists its slices, so an entry's index is a point's.</summary>
    [Fact]
    public void ADeletedEntryOfAPieIsASlice()
    {
        ChartPlot plot = Pie("", """<c:varyColors val="1"/>""", TwoSeriesLegend);

        plot.Series[0].InLegend.ShouldBeTrue();
        plot.Series[0].PointsNotInLegend![1].ShouldBeTrue();
        plot.Series[0].PointsNotInLegend![0].ShouldBeFalse();
    }

    /// <summary>A point that states a label of its own does not take the others' box.</summary>
    [Fact]
    public void ABoxRoundTheLabelsIsNotThatOfAPointWithItsOwn()
    {
        ChartPlot plot = Read(
            Bars(Series(0,
                $"""
                 <c:dLbls>
                   <c:dLbl><c:idx val="1"/><c:showVal val="1"/></c:dLbl>
                   <c:spPr>{RedFill}</c:spPr><c:showVal val="1"/></c:dLbls>
                 """, 1, 2)) + Axes());

        plot.Series[0].LabelAt(0)!.Frame!.Value.Fill.ShouldBe(Red);
        plot.Series[0].LabelAt(1)!.Frame.ShouldBeNull();
    }

    [Fact]
    public void ALabelTakesItsTextPropertiesFromThePointThenTheSeriesThenTheChart()
    {
        ChartPlot plot = Read(
            Bars(Series(0,
                $"""
                 <c:dLbls>
                   <c:dLbl><c:idx val="1"/>
                     <c:layout><c:manualLayout><c:x val="0.02"/><c:y val="-0.03"/></c:manualLayout></c:layout>
                     <c:spPr>{RedFill}</c:spPr>
                     <c:txPr><a:bodyPr/><a:p><a:pPr><a:defRPr sz="1800"/></a:pPr></a:p></c:txPr>
                     <c:showVal val="1"/></c:dLbl>
                   <c:txPr><a:bodyPr/><a:p><a:pPr><a:defRPr sz="1400" b="1">{RedFill}</a:defRPr></a:pPr></a:p></c:txPr>
                   <c:showVal val="1"/></c:dLbls>
                 """, 1, 2)) + Axes(),
            space: """
                   <c:txPr><a:bodyPr/><a:p><a:pPr><a:defRPr>
                     <a:solidFill><a:srgbClr val="00FF00"/></a:solidFill></a:defRPr></a:pPr></a:p></c:txPr>
                   """);

        ChartDataLabel series = plot.Series[0].LabelAt(0)!;
        series.Face.Size.ShouldBe(Length.FromPoints(14));
        series.Face.IsBold.ShouldBe(true);
        series.Face.Colour.ShouldBe(Red);

        ChartDataLabel point = plot.Series[0].LabelAt(1)!;
        point.Face.Size.ShouldBe(Length.FromPoints(18));
        point.Face.Colour.ShouldBe(Red);
        point.Frame!.Value.Fill.ShouldBe(Red);
        point.Offset.ShouldBe((0.02, -0.03));

        // The axis labels have nothing of their own and take the chart's.
        plot.LabelColour.ShouldBe(Colour.FromRgb(0x00FF00));
    }

    [Fact]
    public void ATrendlineKeepsItsDashAndName()
    {
        ChartTrendline trend = Read(Bars(Series(0,
            $"""
             <c:trendline><c:name>Fit</c:name>
               <c:spPr><a:ln w="19050" cap="rnd">{RedFill}<a:prstDash val="sysDot"/></a:ln></c:spPr>
               <c:trendlineType val="linear"/></c:trendline>
             """, 1, 2)) + Axes()).Series[0].Trendlines!.Single();

        trend.Name.ShouldBe("Fit");
        trend.Line.ShouldBe(Red);
        trend.DashPattern.ShouldNotBeNull();
        trend.LineCap.ShouldBe(LineCap.Round);
    }

    [Fact]
    public void ATitleKeepsItsStatedCorner()
    {
        ChartPlot plot = Read(Bars(Series(0, "", 1, 2)) + Axes(),
            """
            <c:title><c:layout><c:manualLayout><c:xMode val="edge"/><c:yMode val="edge"/>
              <c:x val="0.05"/><c:y val="0.02"/></c:manualLayout></c:layout></c:title>
            """);

        plot.TitlePosition.ShouldBe((0.05, 0.02));
    }

    [Fact]
    public void AnAxisLineTurnedOffIsHidden()
    {
        ChartPlot plot = Read(Bars(Series(0, "", 1, 2)) +
            """
            <c:catAx><c:axId val="1"/><c:spPr><a:ln><a:noFill/></a:ln></c:spPr><c:crossAx val="2"/></c:catAx>
            <c:valAx><c:axId val="2"/><c:crossAx val="1"/></c:valAx>
            """);

        plot.CategoryAxisLine.IsHidden.ShouldBeTrue();
        plot.ValueAxisLine.IsHidden.ShouldBeFalse();
    }
}
