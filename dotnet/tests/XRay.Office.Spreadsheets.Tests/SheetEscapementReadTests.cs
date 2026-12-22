using System.Text;
using XRay.Office.Core.Documents;
using XRay.Office.Spreadsheets.Layout;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>Superscript and subscript as the two formats beside SpreadsheetML state them.</summary>
public class SheetEscapementReadTests
{
    private static SpreadsheetPages Read(byte[] content, string name)
    {
        using IPaginatedDocument document = (IPaginatedDocument)new SpreadsheetReader().Read(
            DocumentSource.FromBytes(content, name));
        return (SpreadsheetPages)document.Layout();
    }

    [Theory]
    [InlineData("super 58%", SheetEscapement.Superscript)]
    [InlineData("33% 58%", SheetEscapement.Superscript)]
    [InlineData("-33% 58%", SheetEscapement.Subscript)]
    [InlineData("0% 100%", SheetEscapement.None)]
    public void AnOpenDocumentCellAndSpanStateATextPosition(string stated, SheetEscapement expected)
    {
        SheetLayout sheet = Read(Encoding.UTF8.GetBytes($$"""
            <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
              xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0"
              xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0"
              xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0"
              office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.spreadsheet">
              <office:automatic-styles>
                <style:style style:name="ce1" style:family="table-cell">
                  <style:text-properties style:text-position="{{stated}}"/></style:style>
                <style:style style:name="T1" style:family="text">
                  <style:text-properties style:text-position="{{stated}}"/></style:style>
              </office:automatic-styles>
              <office:body><office:spreadsheet><table:table table:name="One"><table:table-row>
                <table:table-cell table:style-name="ce1" office:value-type="string"><text:p>a</text:p></table:table-cell>
                <table:table-cell office:value-type="string"><text:p>m<text:span text:style-name="T1">2</text:span></text:p></table:table-cell>
              </table:table-row></table:table></office:spreadsheet></office:body></office:document>
            """), "one.fods").Sheets[0];

        sheet.Formats.At(0, 0).Escapement.ShouldBe(expected);
        sheet.Formats.At(0, 1).Escapement.ShouldBe(SheetEscapement.None);
        sheet.PortionsOf(0, 1, "m2", null, sheet.Formats.At(0, 1)).ShouldNotBeNull()[^1].Format.Escapement.ShouldBe(expected);
    }

    [Theory]
    [InlineData(0, SheetEscapement.None)]
    [InlineData(1, SheetEscapement.Superscript)]
    [InlineData(2, SheetEscapement.Subscript)]
    public void ABinaryWorkbooksFontRecordStatesIt(byte stated, SheetEscapement expected)
    {
        byte[] file = File.ReadAllBytes(Corpus.Require("sheet-xls.xls"));

        // Every FONT record of the workbook's stream: its identifier, a size that is its name's length
        // and the sixteen bytes before it, and the escapement eight bytes into the body.
        int patched = 0;
        for (int at = 512; at + 20 < file.Length; at++)
        {
            if (file[at] != 0x31 || file[at + 1] != 0 || file[at + 3] != 0) continue;
            int name = file[at + 18];
            int wide = file[at + 19];
            if (wide > 1 || name is 0 or > 40 || file[at + 2] != 16 + (name * (wide + 1))) continue;

            file[at + 12] = stated;
            patched++;
        }

        patched.ShouldBeGreaterThan(0);
        Read(file, "one.xls").Sheets[0].Formats.At(0, 0).Escapement.ShouldBe(expected);
    }
}
