using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>A number in a cell whose format is <em>Text</em>.</summary>
/// <remarks>
/// The cell still holds a number and the program that wrote it still shows one, against the left
/// edge as the strings beside it. It was dropped: no figure and no trace of one.
/// </remarks>
public class SheetTextFormatNumberTests
{
    [Fact]
    public void ItIsPrintedAndStandsWhereAStringDoes()
    {
        const string styles =
            "<fonts count=\"1\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>"
            + "<fills count=\"1\"><fill><patternFill patternType=\"none\"/></fill></fills>"
            + "<borders count=\"1\"><border/></borders>"
            + "<cellXfs count=\"2\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/>"
            + "<xf numFmtId=\"49\" fontId=\"0\" fillId=\"0\" borderId=\"0\" applyNumberFormat=\"1\"/></cellXfs>";
        DrawnPage page = new SyntheticWorkbook { Styles = styles }
            .Sheet("One",
                "<sheetData><row r=\"1\"><c r=\"A1\" t=\"str\"><v>word</v></c></row>"
                + "<row r=\"2\"><c r=\"A2\" s=\"1\"><v>256.1</v></c></row>"
                + "<row r=\"3\"><c r=\"A3\"><v>12</v></c></row></sheetData>")
            .Read().Drawn();

        double word = page.Runs.Single(run => run.Text == "word").Run.Origin.X.Points;
        page.Runs.Single(run => run.Text == "256.1").Run.Origin.X.Points.ShouldBe(word, 0.01);
        page.Runs.Single(run => run.Text == "12").Run.Origin.X.Points.ShouldBeGreaterThan(word + 10);
    }
}
