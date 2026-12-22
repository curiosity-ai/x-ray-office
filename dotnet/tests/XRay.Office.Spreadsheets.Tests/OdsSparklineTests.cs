using System.Text;
using XRay.Office.Core.Documents;
using XRay.Office.Core.Graphics;
using XRay.Office.Spreadsheets.Layout;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>The sparklines LibreOffice writes into an OpenDocument table, <c>calcext:sparkline-groups</c>.</summary>
public class OdsSparklineTests
{
    private const string Cells =
        "<table:table-row table:style-name=\"ro\">"
        + Cell + "office:value=\"1\"/>" + Cell + "office:value=\"4\"/>" + Cell + "office:value=\"-2\"/>"
        + "<table:table-cell/>" + Cell + "office:value=\"3\"/></table:table-row>";

    private const string Cell = "<table:table-cell office:value-type=\"float\" ";

    /// <summary>The group as LibreOffice 26.8.4.1 writes one it read from an <c>.xlsx</c>.</summary>
    private static string Group(string attributes, params (string Cell, string Range)[] sparklines)
        => "<calcext:sparkline-group calcext:id=\"{00000000-0000-0000-0000-000000000000}\" " + attributes
           + " calcext:color-series=\"#112233\" calcext:color-high=\"#ff0000\">"
           + "<calcext:sparkline-series-complex-color loext:theme-type=\"accent1\" loext:color-type=\"theme\"/>"
           + "<calcext:sparklines>" + string.Concat(sparklines.Select(one =>
               $"<calcext:sparkline calcext:cell-address=\"{one.Cell}\" calcext:data-range=\"{one.Range}\"/>"))
           + "</calcext:sparklines></calcext:sparkline-group>";

    private static SpreadsheetPages Read(string groups, string columns = "", string second = "", string rows = Cells)
    {
        string text =
            "<office:document xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" "
            + "xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" "
            + "xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" "
            + "xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" "
            + "xmlns:loext=\"urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0\" "
            + "xmlns:calcext=\"urn:org:documentfoundation:names:experimental:calc:xmlns:calcext:1.0\" "
            + "office:mimetype=\"application/vnd.oasis.opendocument.spreadsheet\"><office:automatic-styles>"
            + "<style:style style:name=\"ro\" style:family=\"table-row\"><style:table-row-properties "
            + "style:row-height=\"30pt\" style:use-optimal-row-height=\"false\"/></style:style></office:automatic-styles>"
            + $"<office:body><office:spreadsheet><table:table table:name=\"One\">{columns}{rows}"
            + $"<calcext:sparkline-groups>{groups}</calcext:sparkline-groups></table:table>{second}"
            + "</office:spreadsheet></office:body></office:document>";

        using IPaginatedDocument document = (IPaginatedDocument)new SpreadsheetReader().Read(
            DocumentSource.FromBytes(Encoding.UTF8.GetBytes(text), "synthetic.fods"));
        return (SpreadsheetPages)document.Layout();
    }

    [Fact]
    public void AGroupReadsAsLibreOfficeWritesIt()
    {
        SheetSparkline one = Read(Group(
            "calcext:type=\"column\" calcext:line-width=\"2.25pt\" calcext:display-empty-cells-as=\"span\" "
            + "calcext:high=\"true\" calcext:low=\"true\" calcext:display-x-axis=\"true\" calcext:right-to-left=\"true\" "
            + "calcext:min-axis-type=\"custom\" calcext:max-axis-type=\"individual\" calcext:manual-min=\"-7\" "
            + "calcext:manual-max=\"99\" calcext:color-axis=\"#000000\"",
            ("One.F1", "One.A1:One.E1"))).Sheets[0].Sparklines[(0, 5)];

        one.Values.ShouldBe([3, 0.5, -2, 4, 1]);
        (one.Minimum, one.Maximum).ShouldBe((-7, 4));
        one.Style.Kind.ShouldBe(SheetSparklineKind.Column);
        one.Style.LineWeight.Points.ShouldBe(2.25, 0.01);
        one.Style.Series.ShouldBe(Colour.FromRgb(0x112233));
        one.Style.High.ShouldBe(Colour.FromRgb(0xFF0000));
        one.Style.Low.ShouldBe(one.Style.Series);
        one.Style.Axis.ShouldBe(Colour.Black);
        one.Style.Markers.ShouldBeNull();
    }

    [Fact]
    public void ItIsDrawn()
    {
        DrawnPage page = Read(Group("calcext:type=\"column\"", ("One.F1", "One.A1:One.C1"))).Drawn();

        page.FilledPaths.Count(fill => fill.Paint is SolidPaint solid && solid.Colour == Colour.FromRgb(0x112233))
            .ShouldBe(3);
    }

    [Theory]
    [InlineData("$Data.$A$1:$Data.$C$1", "Data")]
    [InlineData("'My. ''own'' sheet'.A1:'My. ''own'' sheet'.C1", "My. 'own' sheet")]
    [InlineData("Data.A1:Data.C1 One.A1:One.C1", "Data")]
    public void ItsValuesMayBeOnALaterSheet(string range, string name)
    {
        string second = $"<table:table table:name=\"{name}\"><table:table-row>"
            + "<table:table-cell office:value-type=\"date\" office:date-value=\"1900-01-01\"/>"
            + "<table:table-cell office:value-type=\"string\"><text:p>x</text:p></table:table-cell>"
            + "<table:table-cell office:value-type=\"boolean\" office:boolean-value=\"true\"/></table:table-row></table:table>";

        Read(Group("", ("One.F1", range)), second: second).Sheets[0].Sparklines[(0, 5)].Values.ShouldBe([2, 0, 1]);
    }

    [Fact]
    public void AHiddenColumnIsLeftOutUnlessTheGroupShowsIt()
    {
        const string Hidden = "<table:table-column/><table:table-column table:visibility=\"collapse\"/>";

        Read(Group("", ("One.F1", "One.A1:One.C1")), Hidden).Sheets[0].Sparklines[(0, 5)].Values.ShouldBe([1, -2]);
        Read(Group("calcext:display-hidden=\"true\"", ("One.F1", "One.A1:One.C1")), Hidden)
            .Sheets[0].Sparklines[(0, 5)].Values.ShouldBe([1, 4, -2]);
    }

    [Fact]
    public void WhatIsNoRangeOrCellIsLeftOut()
        => Read(Group("calcext:line-width=\"x\" calcext:manual-min=\"x\" calcext:min-axis-type=\"custom\"",
            ("One.F1", ""), ("One.G1", "One.A1:One.C2"), ("", "One.A1:One.C1"), ("One.F", "One.A1:One.C1"),
            ("One.H1", "Missing.A1:Missing.C1"), ("One.I1", "'One.A1"), ("One.J1", "$"),
            ("One.K1", "One.A1:One.A1048576"), ("One.L1", "One.A1:One.C1")))
            .Sheets[0].Sparklines.Keys.ShouldBe([(0, 11)]);
}
