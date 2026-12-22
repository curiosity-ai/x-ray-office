using System.Text;
using XRay.Office.Core.Documents;
using XRay.Office.Spreadsheets.Layout;
using Shouldly;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>A picture anchored in an <c>.ods</c> header or footer, which Calc does not draw.</summary>
public class OdsHeaderPictureTests
{
    [Fact]
    public void ItIsPassedOverWithTheTextInsideIt()
    {
        // LibreOffice 26.8.4.1 prints "beforeafter" for this header.
        const string Text =
            "<office:document xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" "
            + "xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" "
            + "xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" "
            + "xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" "
            + "xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" "
            + "xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\" "
            + "office:mimetype=\"application/vnd.oasis.opendocument.spreadsheet\"><office:automatic-styles>"
            + "<style:page-layout style:name=\"pm\"><style:header-style><style:header-footer-properties/>"
            + "</style:header-style></style:page-layout></office:automatic-styles><office:master-styles>"
            + "<style:master-page style:name=\"Default\" style:page-layout-name=\"pm\"><style:header><text:p>before"
            + "<draw:frame text:anchor-type=\"as-char\" svg:width=\"3cm\" svg:height=\"1cm\"><draw:image>"
            + "<office:binary-data>iVBORw0KGgo=</office:binary-data></draw:image><svg:desc>a logo</svg:desc></draw:frame>"
            + "after</text:p></style:header></style:master-page></office:master-styles>"
            + "<office:body><office:spreadsheet><table:table table:name=\"One\"/></office:spreadsheet></office:body>"
            + "</office:document>";

        using IPaginatedDocument document = (IPaginatedDocument)new SpreadsheetReader().Read(
            DocumentSource.FromBytes(Encoding.UTF8.GetBytes(Text), "synthetic.fods"));

        SheetHeaderFooter header = ((SpreadsheetPages)document.Layout()).Sheets[0].Setup.Header.ShouldNotBeNull();
        string.Concat(header.Centre.Segments.Select(segment => segment.Text)).ShouldBe("beforeafter");
    }
}
