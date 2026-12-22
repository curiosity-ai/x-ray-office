using XRay.Office.Core.Documents;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>A formula object of a sheet that has no picture beside it is laid out.</summary>
public sealed class OdsFormulaObjectTests
{
    [Fact]
    public void ItIsDrawnInItsFrame()
    {
        using MemoryStream package = OdfFormulaPackage.Write(
            "spreadsheet",
            "<office:body><office:spreadsheet><table:table table:name=\"S\"><table:shapes>"
            + OdfFormulaPackage.Frame("svg:x=\"2cm\" svg:y=\"2cm\" svg:width=\"4cm\" svg:height=\"2cm\"")
            + "</table:shapes><table:table-row><table:table-cell/></table:table-row></table:table></office:spreadsheet></office:body>",
            "<mfrac><mi>a</mi><mi>b</mi></mfrac>");
        using DocumentSource source = DocumentSource.FromStream(package, "sheet.ods");
        using IDocument document = new SpreadsheetReader().Read(source);
        PlacedDrawingSink sink = new();
        ((IPaginatedDocument)document).Layout()[0].Draw(sink);

        sink.Runs.Select(run => run.Run.Text).ShouldContain("a");
        sink.Runs.Select(run => run.Run.Text).ShouldContain("b");
    }
}
