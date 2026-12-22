using System.Xml.Linq;
using XRay.Office.Core.Charts;
using Shouldly;

namespace XRay.Office.OpenDocument.Tests;

/// <summary>What the ODF reader makes of a series' <c>chart:error-indicator</c>.</summary>
public class OdfChartErrorBarTests
{
    private const string Chart = "urn:oasis:names:tc:opendocument:xmlns:chart:1.0";

    private static ChartErrorBars Read(string indicator, string properties)
    {
        XElement document = XElement.Parse(
            $"""
             <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                 xmlns:chart="{Chart}"
                 xmlns:svg="urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0"
                 xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0"
                 xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0"
                 xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0">
               <office:automatic-styles>
                 <style:style style:name="e" style:family="chart"><style:chart-properties {properties}/></style:style>
               </office:automatic-styles>
               <office:body><office:chart>
                 <chart:chart chart:class="chart:bar" svg:width="12cm" svg:height="7cm">
                   <chart:plot-area>
                     <chart:axis chart:dimension="x"/><chart:axis chart:dimension="y"/>
                     <chart:series chart:values-cell-range-address="local-table.$B$2:.$B$3">
                       <chart:error-indicator chart:style-name="e" {indicator}/>
                     </chart:series>
                   </chart:plot-area>
                   <table:table table:name="local-table">
                     <table:table-row><table:table-cell/>
                       <table:table-cell><text:p>s</text:p></table:table-cell><table:table-cell/></table:table-row>
                     <table:table-row><table:table-cell/>
                       <table:table-cell office:value="15"/><table:table-cell office:value="3"/></table:table-row>
                     <table:table-row><table:table-cell/>
                       <table:table-cell office:value="22"/><table:table-cell office:value="4"/></table:table-row>
                   </table:table>
                 </chart:chart>
               </office:chart></office:body>
             </office:document>
             """);

        return OdfChartPlot.Read(
                document.Descendants(XName.Get("chart", Chart)).Single(), new OdfChartStyles(document))!
            .Series[0].ErrorBars!.ShouldHaveSingleItem();
    }

    [Fact]
    public void AConstantIndicatorKeepsBothLimitsAndItsSides()
    {
        ChartErrorBars bars = Read("chart:dimension=\"y\"",
            """
            chart:error-category="constant" chart:error-upper-limit="5" chart:error-lower-limit="2"
            chart:error-upper-indicator="true" chart:error-lower-indicator="false"
            """);

        bars.Source.ShouldBe(ChartErrorSource.Fixed);
        (bars.Value, bars.MinusValue).ShouldBe((5.0, 2.0));
        (bars.ShowsPlus, bars.ShowsMinus).ShouldBe((true, false));
        bars.AlongX.ShouldBeFalse();
    }

    [Fact]
    public void ACellRangeIndicatorReadsItsLengthsFromTheTable()
    {
        ChartErrorBars bars = Read("chart:dimension=\"x\"",
            """
            chart:error-category="cell-range" chart:error-upper-range="local-table.$C$2:.$C$3"
            chart:error-upper-indicator="true"
            """);

        bars.Source.ShouldBe(ChartErrorSource.Custom);
        bars.AlongX.ShouldBeTrue();
        bars.Plus.ShouldBe([3.0, 4.0]);
    }
}
