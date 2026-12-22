using XRay.Office.Core.Graphics;
using XRay.Office.Spreadsheets.Layout;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>The sparklines of a worksheet's extension list.</summary>
public class XlsxSparklineTests
{
    private static readonly Colour Series = Colour.FromRgb(0x112233);
    private static readonly Colour High = Colour.FromRgb(0xFF0000);

    private static SpreadsheetPages Read(string attributes, string sparklines, string before = "", string row = "")
        => new SyntheticWorkbook().Sheet(
            "One",
            before + "<sheetData><row r=\"1\" ht=\"30\" customHeight=\"1\">"
            + "<c r=\"A1\"><v>1</v></c><c r=\"B1\"><v>4</v></c><c r=\"C1\"><v>-2</v></c><c r=\"E1\"><v>3</v></c>"
            + "</row>" + row + "</sheetData>"
            + "<extLst><ext uri=\"{05C60535-1F16-4fd2-B633-F4F36F0B64E0}\">"
            + "<x14:sparklineGroups xmlns:x14=\"http://schemas.microsoft.com/office/spreadsheetml/2009/9/main\" "
            + "xmlns:xm=\"http://schemas.microsoft.com/office/excel/2006/main\">"
            + $"<x14:sparklineGroup {attributes}><x14:colorSeries rgb=\"FF112233\"/><x14:colorHigh rgb=\"FFFF0000\"/>"
            + $"<x14:sparklines>{sparklines}</x14:sparklines></x14:sparklineGroup>"
            + "</x14:sparklineGroups></ext></extLst>").Read();

    private static string One(string values, string cell)
        => $"<x14:sparkline><xm:f>{values}</xm:f><xm:sqref>{cell}</xm:sqref></x14:sparkline>";

    private static List<DrawnFill> Fills(DrawnPage page, Colour colour)
        => [.. page.FilledPaths.Where(fill => fill.Paint is SolidPaint solid && solid.Colour == colour)];

    [Fact]
    public void ALineRunsThroughTheValuesAndMarksWhatItIsAskedTo()
    {
        DrawnPage page = Read("high=\"1\" lineWeight=\"2\"", One("One!A1:C1", "F1")).Drawn();

        DrawnStroke line = page.StrokedPaths.ShouldHaveSingleItem();
        ((SolidPaint)line.Stroke.Paint).Colour.ShouldBe(Series);
        line.Stroke.Width.Points.ShouldBe(2, 0.01);

        // Thirty points of row less the border at each edge: the highest value is at the top.
        line.Bounds.Height.Points.ShouldBe(21, 0.2);
        DrawnFill marker = Fills(page, High).ShouldHaveSingleItem();
        (marker.Bounds.Y + (marker.Bounds.Height / 2)).Points.ShouldBe(line.Bounds.Y.Points, 0.1);
    }

    [Fact]
    public void ColumnsStandOnZero()
    {
        DrawnPage page = Read("type=\"column\"", One("One!A1:C1", "F1")).Drawn();

        List<DrawnFill> columns = Fills(page, Series);
        columns.Count.ShouldBe(3);
        columns[0].Bounds.Bottom.Points.ShouldBe(columns[1].Bounds.Bottom.Points, 0.01);
        columns[2].Bounds.Y.Points.ShouldBe(columns[0].Bounds.Bottom.Points, 0.01);
        (columns[1].Bounds.Height.Points / columns[0].Bounds.Height.Points).ShouldBe(4, 0.05);
    }

    [Fact]
    public void WinsAndLossesHaveOneHeight()
    {
        List<DrawnFill> columns = Fills(Read("type=\"stacked\"", One("One!A1:C1", "F1")).Drawn(), Series);

        columns.Count.ShouldBe(3);
        columns[1].Bounds.Height.Points.ShouldBe(columns[0].Bounds.Height.Points, 0.01);
        columns[2].Bounds.Y.ShouldBeGreaterThan(columns[0].Bounds.Y);
    }

    [Theory]
    [InlineData("gap", null)]
    [InlineData("zero", 0.0)]
    [InlineData("span", 0.5)]
    public void AnEmptyCellIsWhatTheGroupSaysItIs(string empty, double? expected)
    {
        SheetLayout sheet = Read($"displayEmptyCellsAs=\"{empty}\"", One("One!C1:E1", "F1")).Sheets[0];

        sheet.Sparklines[(0, 5)].Values.ShouldBe([-2, expected, 3]);
    }

    [Fact]
    public void AHiddenCellIsLeftOutUnlessTheGroupShowsIt()
    {
        const string Hidden = "<cols><col min=\"2\" max=\"2\" width=\"9\" hidden=\"1\"/></cols>";

        Read("", One("One!A1:C1", "F1"), Hidden).Sheets[0].Sparklines[(0, 5)].Values.ShouldBe([1, -2]);
        Read("displayHidden=\"1\"", One("One!A1:C1", "F1"), Hidden)
            .Sheets[0].Sparklines[(0, 5)].Values.ShouldBe([1, 4, -2]);
    }

    [Fact]
    public void AGroupsScaleIsSharedWhenItSaysSo()
    {
        string both = One("One!A1:B1", "F1") + One("One!C1:C1", "G1");

        Read("minAxisType=\"group\"", both).Sheets[0].Sparklines[(0, 5)].Minimum.ShouldBe(-2);
        Read("", both).Sheets[0].Sparklines[(0, 5)].Minimum.ShouldBe(1);
        Read("minAxisType=\"custom\" manualMin=\"-7\"", both).Sheets[0].Sparklines[(0, 5)].Minimum.ShouldBe(-7);
    }

    [Fact]
    public void RangesTooLargeToReadAreLeftOut()
    {
        // Three whole columns are more than the budget, which stops at the first that passes it.
        SheetLayout sheet = Read(
            "", One("One!A1:A1048576", "F1") + One("One!B1:B1048576", "G1") + One("One!A1:C1", "H1")
                + One("One!A1:C3", "I1") + One("Missing!A1:C1", "J1")).Sheets[0];

        sheet.Sparklines.Keys.ShouldBe([(0, 7)]);
    }
}
