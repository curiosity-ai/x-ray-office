using XRay.Office.Core.Graphics;
using XRay.Office.Spreadsheets.Layout;
using Shouldly;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>
/// What the style a table is drawn in puts under its cells.
/// </summary>
/// <remarks>
/// The style is stated by the <c>table</c> part and by no cell. Read without it, a workbook made of
/// one of Excel's templates lost every band and header fill it had, and a header whose own font is
/// white was white on white.
/// </remarks>
public class XlsxTableStyleTests
{
    private const string Rows =
        "<sheetData><row r=\"2\"><c r=\"B2\" t=\"str\"><v>a</v></c></row></sheetData>";

    private static SheetLayout Read(string table, string? styles = null)
    {
        SyntheticWorkbook book = styles is null
            ? new SyntheticWorkbook()
            : new SyntheticWorkbook { Styles = styles };
        return book.Sheet("One", Rows, [table]).Read().Sheets[0];
    }

    private static string? Fill(SheetLayout sheet, int row, int column)
        => sheet.Formatting.At(row, column).Background?.ToString();

    [Fact]
    public void APresetFillsItsHeaderAndItsBands()
    {
        // B2:C6: a header, three rows of data and a total.
        SheetLayout sheet = Read(SyntheticWorkbook.Table(
            "B2:C6", "TableStyleMedium2", "totalsRowCount=\"1\"", "showRowStripes=\"1\""));

        Fill(sheet, 1, 1).ShouldBe("#4F81BD");
        sheet.Formats.At(1, 1).Colour.ShouldBe(Colour.White);
        sheet.Formats.At(1, 1).FontWeight.ShouldBe(700);

        Fill(sheet, 2, 1).ShouldBe("#DCE6F2");
        Fill(sheet, 3, 1).ShouldBeNull();
        Fill(sheet, 4, 2).ShouldBe("#DCE6F2");
        sheet.Formats.At(2, 1).Colour.ShouldBe(Colour.Black);
        sheet.Formats.At(2, 1).FontWeight.ShouldBe(400);

        // The total is neither banded nor filled, and is ruled off from the rows above it.
        Fill(sheet, 5, 1).ShouldBeNull();
        sheet.Formatting.At(5, 1).Borders.Top.IsNone.ShouldBeFalse();
        sheet.Formats.At(5, 1).FontWeight.ShouldBe(700);

        // The cells either side of the table.
        Fill(sheet, 1, 3).ShouldBeNull();
        Fill(sheet, 6, 1).ShouldBeNull();
    }

    [Fact]
    public void WhatTheTableDoesNotShowIsNotDrawn()
    {
        SheetLayout sheet = Read(SyntheticWorkbook.Table("B2:C6", "TableStyleMedium2", "headerRowCount=\"0\""));

        for (int row = 1; row < 6; row++) Fill(sheet, row, 1).ShouldBeNull();
    }

    [Fact]
    public void WhatACellStatesItselfWins()
    {
        const string styles =
            "<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font>"
            + "<font><color rgb=\"FF00FF00\"/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>"
            + "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill>"
            + "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFFF0000\"/></patternFill></fill></fills>"
            + "<borders count=\"1\"><border/></borders>"
            + "<cellXfs count=\"2\"><xf fontId=\"0\" fillId=\"0\" borderId=\"0\"/>"
            + "<xf fontId=\"1\" fillId=\"1\" borderId=\"0\" applyFont=\"1\" applyFill=\"1\"/></cellXfs>";
        SheetLayout sheet = new SyntheticWorkbook { Styles = styles }
            .Sheet("One",
                "<sheetData><row r=\"2\"><c r=\"B2\" s=\"1\" t=\"str\"><v>a</v></c>"
                + "<c r=\"C2\" t=\"str\"><v>b</v></c></row></sheetData>",
                [SyntheticWorkbook.Table("B2:C6", "TableStyleMedium2")])
            .Read().Sheets[0];

        Fill(sheet, 1, 1).ShouldBe("#FF0000");
        sheet.Formats.At(1, 1).Colour.ToString().ShouldBe("#00FF00");

        // And per property: the cell says nothing about its weight, so the header's bold stands.
        sheet.Formats.At(1, 1).FontWeight.ShouldBe(700);
        Fill(sheet, 1, 2).ShouldBe("#4F81BD");
    }

    [Fact]
    public void ACellStatingNoFillIsNotFilledByItsColumn()
    {
        const string styles =
            "<fonts count=\"1\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>"
            + "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill>"
            + "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFFF0000\"/></patternFill></fill></fills>"
            + "<borders count=\"1\"><border/></borders>"
            + "<cellXfs count=\"2\"><xf fontId=\"0\" fillId=\"0\" borderId=\"0\"/>"
            + "<xf fontId=\"0\" fillId=\"1\" borderId=\"0\" applyFill=\"1\"/></cellXfs>";
        SheetLayout sheet = new SyntheticWorkbook { Styles = styles }
            .Sheet("One",
                "<cols><col min=\"2\" max=\"3\" width=\"9\" style=\"1\"/></cols>"
                + "<sheetData><row r=\"2\"><c r=\"B2\" s=\"0\" t=\"str\"><v>a</v></c></row>"
                + "<row r=\"9\"><c r=\"B9\" s=\"0\" t=\"str\"><v>b</v></c></row></sheetData>",
                [SyntheticWorkbook.Table("B2:C6", "TableStyleMedium2")])
            .Read().Sheets[0];

        Fill(sheet, 1, 1).ShouldBe("#4F81BD");
        Fill(sheet, 8, 1).ShouldBeNull();

        // A cell that is not there has its column's.
        Fill(sheet, 8, 2).ShouldBe("#FF0000");
    }

    [Fact]
    public void AWorkbooksOwnStyleIsReadFromItsDifferences()
    {
        const string styles =
            "<fonts count=\"1\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>"
            + "<fills count=\"1\"><fill><patternFill patternType=\"none\"/></fill></fills>"
            + "<borders count=\"1\"><border/></borders>"
            + "<cellXfs count=\"1\"><xf fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellXfs>"
            + "<dxfs count=\"3\">"
            + "<dxf><font><color rgb=\"FF112233\"/></font><border><left style=\"thin\"><color rgb=\"FF445566\"/></left>"
            + "<horizontal style=\"thin\"><color rgb=\"FF778899\"/></horizontal></border></dxf>"
            + "<dxf><fill><patternFill><bgColor rgb=\"FFAABBCC\"/></patternFill></fill></dxf>"
            + "<dxf><fill><patternFill><bgColor rgb=\"FFDDEEFF\"/></patternFill></fill></dxf></dxfs>"
            + "<tableStyles count=\"1\"><tableStyle name=\"Mine 2\" pivot=\"0\" count=\"3\">"
            + "<tableStyleElement type=\"wholeTable\" dxfId=\"0\"/>"
            + "<tableStyleElement type=\"firstRowStripe\" size=\"2\" dxfId=\"1\"/>"
            + "<tableStyleElement type=\"lastColumn\" dxfId=\"2\"/></tableStyle></tableStyles>";
        SheetLayout sheet = Read(
            SyntheticWorkbook.Table("B2:D7", "Mine 2", info: "showRowStripes=\"1\" showLastColumn=\"1\""),
            styles);

        Fill(sheet, 1, 1).ShouldBeNull();
        sheet.Formats.At(1, 1).Colour.ToString().ShouldBe("#112233");

        // Bands of two and one.
        Fill(sheet, 2, 1).ShouldBe("#AABBCC");
        Fill(sheet, 3, 1).ShouldBe("#AABBCC");
        Fill(sheet, 4, 1).ShouldBeNull();
        Fill(sheet, 5, 1).ShouldBe("#AABBCC");

        // The last column is of a higher priority than a band.
        Fill(sheet, 2, 3).ShouldBe("#DDEEFF");

        // `left` is the table's own edge and not each cell's.
        sheet.Formatting.At(2, 1).Borders.Left.IsNone.ShouldBeFalse();
        sheet.Formatting.At(2, 2).Borders.Left.IsNone.ShouldBeTrue();
        sheet.Formatting.At(2, 2).Borders.Bottom.IsNone.ShouldBeFalse();
        sheet.Formatting.At(6, 2).Borders.Bottom.IsNone.ShouldBeTrue();
    }

    [Fact]
    public void ATableDoesNotGrowThePrintedArea()
    {
        // `ScTable::GetPrintArea` asks for the cells' own attributes. A template often states a
        // hundred empty rows of table, and each page of them would be a page of bands.
        SheetLayout sheet = Read(SyntheticWorkbook.Table(
            "B2:C1000", "TableStyleMedium2", info: "showRowStripes=\"1\""));

        sheet.Formatting.Cells.ShouldBeEmpty();
        sheet.Formatting.Rows.ShouldBeEmpty();
        sheet.Formatting.StatedAt(2, 1).Background.ShouldBeNull();
        Fill(sheet, 998, 1).ShouldBe("#DCE6F2");
    }
}
