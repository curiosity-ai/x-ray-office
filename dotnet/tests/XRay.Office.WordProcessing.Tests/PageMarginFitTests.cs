using System.Text;
using XRay.Office.Core.Documents;
using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// Top and bottom margins that leave no body shrink in proportion until 1 mm of one is left, so the text is
/// drawn on the page instead of off it (965bf358cc3).
/// </summary>
/// <remarks>
/// 26.8.4.1 draws the same pages with nothing on them; 27.2 beta 1 puts the DOCX's lines at 394.6 pt, one to a page.
/// </remarks>
public sealed class PageMarginFitTests
{
    [Fact]
    public void MarginsTallerThanTheSheetShrinkInADocx()
    {
        WordProcessingPages pages = MiniDocx.Layout(
            "<w:p><w:r><w:t>one</w:t></w:r></w:p><w:p><w:r><w:t>two</w:t></w:r></w:p>",
            sectionProperties: Section(11000, 11000));

        pages.Pages.Count.ShouldBe(2);
        pages.Pages[0].BodyArea.Y.Points.ShouldBe(394.6, 0.1);
        pages.Pages[0].BodyArea.Height.Points.ShouldBe(2.83, 0.1);
    }

    [Fact]
    public void MarginsTallerThanTheSheetShrinkInAnRtf()
    {
        const string Rtf = @"{\rtf1\ansi\deff0\sectd\pgwsxn11906\pghsxn1000\margtsxn1080\margbsxn1080 Text\par}";
        using DocumentSource source = DocumentSource.FromBytes(Encoding.ASCII.GetBytes(Rtf), "margins.rtf");
        using IDocument document = new WordProcessingReader().Read(source);

        LaidOutPage page = ((WordProcessingPages)((IPaginatedDocument)document).Layout()).Pages[0];

        page.BodyArea.Height.Points.ShouldBe(2.83, 0.1);
        page.BodyArea.Bottom.Points.ShouldBeLessThan(50);
    }

    /// <summary>A sliver of a body is one LibreOffice 26.8 draws in, so it is left where it is.</summary>
    [Theory]
    [InlineData(7900)]
    [InlineData(1440)]
    public void MarginsThatLeaveSomethingAreKept(int margin)
        => MiniDocx.Layout("<w:p/>", sectionProperties: Section(margin, margin))
            .Pages[0].BodyArea.Y.Points.ShouldBe(margin / 20d, 0.1);

    private static string Section(int top, int bottom)
        => $"""
            <w:pgSz w:w="12240" w:h="15840"/>
            <w:pgMar w:top="{top}" w:right="1440" w:bottom="{bottom}" w:left="1440" w:header="720" w:footer="720"/>
            """;
}
