using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Spreadsheets.Layout;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>How a worksheet's cells are laid out over their neighbours and in their rows.</summary>
public class XlsxCellLayoutTests
{
    /// <summary>The formats: 1 centred across, 2 plain with a right border, 3 superscript, 4 subscript.</summary>
    private const string Styles =
        "<fonts count=\"3\"><font><sz val=\"20\"/><name val=\"Liberation Sans\"/></font>"
        + "<font><vertAlign val=\"superscript\"/><sz val=\"20\"/><name val=\"Liberation Sans\"/></font>"
        + "<font><vertAlign val=\"subscript\"/><sz val=\"20\"/><name val=\"Liberation Sans\"/></font></fonts>"
        + "<fills count=\"1\"><fill><patternFill patternType=\"none\"/></fill></fills>"
        + "<borders count=\"2\"><border/><border><right style=\"thin\"/></border></borders>"
        + "<cellXfs count=\"5\"><xf/>"
        + "<xf applyAlignment=\"1\"><alignment horizontal=\"centerContinuous\"/></xf>"
        + "<xf borderId=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"centerContinuous\"/></xf>"
        + "<xf fontId=\"1\" applyFont=\"1\"/><xf fontId=\"2\" applyFont=\"1\"/></cellXfs>";

    private static SpreadsheetPages Read(string body)
        => new SyntheticWorkbook { Styles = Styles }.Sheet("One", body).Read();

    private static string Text(string reference, string text, int style = 0)
        => $"<c r=\"{reference}\" s=\"{style}\" t=\"str\"><v>{text}</v></c>";

    private static DrawnGlyphRun Run(DrawnPage page, string text)
        => page.Runs.Single(run => run.Text == text);

    [Fact]
    public void ATextCentredAcrossASelectionIsCentredOverItsEmptyCells()
    {
        const string Columns = "<cols><col min=\"1\" max=\"4\" width=\"8\" customWidth=\"1\"/></cols>";

        SpreadsheetPages pages = Read(
            Columns + "<sheetData><row r=\"1\">" + Text("A1", "ab", 1) + "<c r=\"B1\" s=\"1\"/><c r=\"C1\" s=\"2\"/>"
            + Text("D1", "x") + "</row></sheetData>");
        DrawnPage page = pages.Drawn();

        // D starts three columns in, so the middle of the three is half way to it.
        DrawnGlyphRun text = Run(page, "ab");
        double left = Run(Read(Columns + "<sheetData><row r=\"1\">" + Text("A1", "x") + "</row></sheetData>").Drawn(), "x")
            .Origin.X.Points;
        double across = Run(page, "x").Origin.X.Points - left;
        ((text.Origin.X + (text.Width / 2)).Points - left).ShouldBe(across / 2, 2);

        // The block's right border is its last cell's.
        pages.Sheets[0].Formatting.At(0, 0).Borders.Right.IsNone.ShouldBeFalse();
    }

    [Fact]
    public void ACellThatDoesNotStateTheAlignmentEndsTheSelection()
    {
        SpreadsheetPages pages = Read(
            "<sheetData><row r=\"1\">" + Text("A1", "ab", 1) + "<c r=\"C1\" s=\"1\"/></row></sheetData>");

        pages.Sheets[0].IsMerged(0, 0).ShouldBeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATextTallerThanARowOfSetHeightIsCutToIt(bool set)
    {
        string height = set ? "customHeight=\"1\"" : string.Empty;
        SpreadsheetPages pages = Read(
            $"<sheetData><row r=\"1\" ht=\"10\" {height}>" + Text("A1", "tall") + "</row></sheetData>");

        PlacedDrawingSink sink = new();
        pages.Pages[0].Draw(sink);

        bool cut = sink.Clips.Exists(clip => Math.Abs(clip.Height.Points - 10) < 0.2);
        cut.ShouldBe(set);
    }

    [Fact]
    public void ACellInSuperscriptOrSubscriptIsSmallerAndOffTheLine()
    {
        DrawnPage page = Read(
            "<sheetData><row r=\"1\">" + Text("A1", "line") + Text("B1", "up", 3) + Text("C1", "down", 4)
            + "</row></sheetData>").Drawn();

        DrawnGlyphRun line = Run(page, "line");
        line.Run.FontSize.Points.ShouldBe(20, 0.1);

        foreach ((string text, int direction) in new[] { ("up", -1), ("down", 1) })
        {
            DrawnGlyphRun moved = Run(page, text);
            moved.Run.FontSize.Points.ShouldBe(11.6, 0.1);
            Math.Sign((moved.Origin.Y - line.Origin.Y).Points).ShouldBe(direction);
        }
    }

    [Fact]
    public void ARunInSuperscriptStandsAboveTheTextBesideIt()
    {
        DrawnPage page = Read(
            "<sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><r><t>m</t></r>"
            + "<r><rPr><vertAlign val=\"superscript\"/><sz val=\"20\"/><rFont val=\"Liberation Sans\"/></rPr><t>2</t></r>"
            + "</is></c></row></sheetData>").Drawn();

        Run(page, "2").Origin.Y.ShouldBeLessThan(Run(page, "m").Origin.Y);
        Run(page, "2").Run.FontSize.Points.ShouldBe(11.6, 0.1);
    }

    [Fact]
    public void WhatOnlyHiddenColumnsHoldAddsNoPages()
    {
        // The repeated row prints on every page there is, so an extra page would not be empty.
        const string Rows =
            "<sheetData><row r=\"1\"><c r=\"A1\" t=\"str\"><v>a</v></c></row>"
            + "<row r=\"200\"><c r=\"C200\" t=\"str\"><v>list</v></c></row></sheetData>";

        Read("<cols><col min=\"3\" max=\"3\" width=\"9\" hidden=\"1\"/></cols>" + Rows).Pages.Count.ShouldBe(1);
        Read(Rows).Pages.Count.ShouldBeGreaterThan(1);
    }
}
