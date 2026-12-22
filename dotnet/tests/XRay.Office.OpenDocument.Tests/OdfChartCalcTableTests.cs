using System.Xml.Linq;
using Shouldly;
using XRay.Office.Core.Charts;
using Xunit;

namespace XRay.Office.OpenDocument.Tests;

/// <summary>
/// A scatter chart as Calc writes one: the numbers named by sheet range, the header cell and the
/// first value each marked with the range it came from, and the X values on the first series alone.
/// </summary>
public sealed class OdfChartCalcTableTests
{
    private static ChartPlot Read()
    {
        static string Cell(string value, string? range) => $"""
            <table:table-cell office:value="{value}"><text:p>{value}</text:p>{(
                range is null ? "" : $"<draw:g><svg:desc>{range}</svg:desc></draw:g>")}</table:table-cell>
            """;

        XDocument document = XDocument.Parse(
            $"""
             <office:document
                 xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                 xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0"
                 xmlns:chart="urn:oasis:names:tc:opendocument:xmlns:chart:1.0"
                 xmlns:draw="urn:oasis:names:tc:opendocument:xmlns:drawing:1.0"
                 xmlns:svg="urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0"
                 xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0"
                 xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0">
               <office:automatic-styles>
                 <style:style style:name="s" style:family="chart">
                   <style:chart-properties chart:symbol-type="named-symbol" chart:symbol-name="circle"
                                           chart:symbol-width="0.5cm" chart:symbol-height="0.5cm"/>
                   <style:graphic-properties draw:stroke="none"/>
                 </style:style>
               </office:automatic-styles>
               <office:body><office:chart>
                 <chart:chart chart:class="chart:scatter" svg:width="12cm" svg:height="7cm">
                   <chart:plot-area>
                     <chart:axis chart:dimension="x"/><chart:axis chart:dimension="y"/>
                     <chart:series chart:style-name="s" chart:class="chart:scatter"
                         chart:values-cell-range-address="S.H2:S.H3" chart:label-cell-address="S.H1:S.H1">
                       <chart:domain table:cell-range-address="S.G2:S.G3"/>
                     </chart:series>
                     <chart:series chart:style-name="s" chart:class="chart:scatter"
                         chart:values-cell-range-address="S.K2:S.K3" chart:label-cell-address="S.K1:S.K1"/>
                   </chart:plot-area>
                   <table:table table:name="local-table">
                     <table:table-row><table:table-cell/>{Cell("0", "S.G1:S.G1")}{Cell("1", "S.H1:S.H1")}{Cell("2", "S.K1:S.K1")}</table:table-row>
                     <table:table-row><table:table-cell/>{Cell("15", "S.G2:S.G3")}{Cell("3", "S.H2:S.H3")}{Cell("7", "S.K2:S.K3")}</table:table-row>
                     <table:table-row><table:table-cell/>{Cell("22", null)}{Cell("4", null)}{Cell("8", null)}</table:table-row>
                   </table:table>
                 </chart:chart>
               </office:chart></office:body>
             </office:document>
             """);

        XName chart = XName.Get("chart", "urn:oasis:names:tc:opendocument:xmlns:chart:1.0");
        return OdfChartPlot.Read(document.Descendants(chart).Single(), new OdfChartStyles(document.Root))!;
    }

    [Fact]
    public void ARangeMarkedBelowTheHeaderFindsItsColumn()
    {
        ChartPlot plot = Read();

        plot.Series[0].Values.ShouldBe([3.0, 4.0]);
        plot.Series[1].Values.ShouldBe([7.0, 8.0]);
    }

    [Fact]
    public void EverySeriesSharesTheFirstOnesXValues()
        => Read().Series.ShouldAllBe(one => one.XValues!.SequenceEqual(new double?[] { 15.0, 22.0 }));

    [Fact]
    public void ASeriesWithoutAStrokeIsPointsOfTheStatedSize()
    {
        ChartSeries series = Read().Series[0];

        series.HasLine.ShouldBeFalse();
        series.Marker.ShouldBe(ChartMarker.Circle);
        series.MarkerSize!.Value.Points.ShouldBe(14.17, 0.05);
    }
}
