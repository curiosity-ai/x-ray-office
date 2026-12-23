using Shouldly;
using XRay.Office.Core.Documents;
using XRay.Office.Spreadsheets.Layout;
using XRay.Office.TestKit;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>Tests a sheet laid out as one page its own size, for a picture of the sheet.</summary>
public sealed class SheetOnOnePageTests
{
    [Theory]
    [InlineData("sheet-print-xlsx.xlsx")]
    [InlineData("sheet-drawing-across-break.xlsx")]
    [InlineData("sheet-xlsx.xlsx")]
    public void EverySheetIsOnePageThatHoldsAllOfIt(string fixture)
    {
        using IPaginatedDocument document = (IPaginatedDocument)OfficeDocument.Open(Corpus.Require(fixture));
        SpreadsheetPages printed = (SpreadsheetPages)document.Layout();

        foreach (SheetLayout sheet in printed.Sheets.Where(static sheet => !sheet.IsHidden && sheet.PrintedRange.IsValid))
        {
            SheetPage page = sheet.OnOnePage().Pages.ShouldHaveSingleItem();

            SheetRange range = sheet.PrintedRange;
            page.Size.Width.ShouldBeGreaterThanOrEqualTo(sheet.Grid.Columns.TotalPrintedSize(range.FirstColumn, range.LastColumn));
            page.Size.Height.ShouldBeGreaterThanOrEqualTo(sheet.Grid.Rows.TotalPrintedSize(range.FirstRow, range.LastRow));
        }
    }

    [Fact]
    public void TheSheetKeepsItsOwnPrintSetup()
    {
        using IPaginatedDocument document = (IPaginatedDocument)OfficeDocument.Open(Corpus.Require("sheet-print-xlsx.xlsx"));
        SheetLayout sheet = ((SpreadsheetPages)document.Layout()).Sheets[0];
        SheetPrintSetup setup = sheet.Setup;

        sheet.OnOnePage();

        sheet.Setup.ShouldBeSameAs(setup);
    }
}
