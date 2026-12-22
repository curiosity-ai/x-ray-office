using XRay.Office.Core.Graphics;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>The colour codes and pictures of a worksheet's header.</summary>
public class XlsxHeaderPictureTests
{
    private const string Vml =
        "<xml xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\">"
        + "<v:shape id=\"CH\" type=\"#_x0000_t75\" style=\"position:absolute;margin-left:0;width:36pt;height:18pt\">"
        + "<v:imagedata o:relid=\"rId1\" o:title=\"logo\"/></v:shape></xml>";

    private static SyntheticWorkbook Workbook(string header)
        => new SyntheticWorkbook().Sheet(
            "One",
            "<sheetData><row r=\"1\"><c r=\"A1\"><v>1</v></c></row></sheetData>"
            + $"<headerFooter><oddHeader>{header}</oddHeader></headerFooter><legacyDrawingHF r:id=\"rId1\"/>",
            parts: [("vmlDrawing", "drawings/vmlDrawing1.vml", Vml)]);

    [Fact]
    public void AColourCodeColoursWhatFollowsItInItsSection()
    {
        DrawnPage page = Workbook("&amp;L&amp;KFF0000red&amp;Rplain").Read().Drawn();

        Colour Of(string text)
            => ((SolidPaint)page.Runs.Single(run => run.Text == text).Paint).Colour;

        Of("red").ShouldBe(Colour.FromRgb(0xFF0000));
        Of("plain").ShouldBe(Colour.Black);
    }

    [Fact]
    public void AThemeColourCodeIsAThemeSlotAndATint()
    {
        // With no theme part every slot is black, and +049 takes it 49 % of the way to white.
        DrawnPage page = Workbook("&amp;C&amp;K04+049tinted").Read().Drawn();

        ((SolidPaint)page.Runs.Single(one => one.Text == "tinted").Paint).Colour
            .ShouldBe(Colour.FromRgb(0x7D7D7D));
    }

    [Fact]
    public void APictureCodeDrawsTheSectionsPicture()
    {
        SyntheticWorkbook book = Workbook("&amp;C&amp;G");
        book.Linked["drawings/vmlDrawing1.vml"] = ("image", "media/image1.png", SyntheticWorkbook.RedPixel);

        DrawnPage page = book.Read().Drawn();

        var picture = page.Images.ShouldHaveSingleItem();
        picture.Width.Points.ShouldBe(36, 0.01);
        picture.Height.Points.ShouldBe(18, 0.01);
        (picture.X + (picture.Width / 2)).Points.ShouldBe(page.Size.Width.Points / 2, 0.5);
    }

    [Fact]
    public void WithoutItsCodeThePictureIsNotDrawn()
    {
        SyntheticWorkbook book = Workbook("&amp;Ctext");
        book.Linked["drawings/vmlDrawing1.vml"] = ("image", "media/image1.png", SyntheticWorkbook.RedPixel);

        book.Read().Drawn().Images.ShouldBeEmpty();
    }
}
