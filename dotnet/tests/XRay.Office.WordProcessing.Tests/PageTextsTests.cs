using Shouldly;
using XRay.Office.WordProcessing.Layout;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>Tests the text each laid-out page gives back, which tells another reader of the file where its pages are.</summary>
public class PageTextsTests
{
    private const string PageBreak = """<w:p><w:r><w:br w:type="page"/></w:r></w:p>""";

    private static string Paragraph(string text) => $"""<w:p><w:r><w:t xml:space="preserve">{text}</w:t></w:r></w:p>""";

    private static string Cell(string text)
        => $"""<w:tc><w:tcPr><w:tcW w:w="4000" w:type="dxa"/></w:tcPr>{Paragraph(text)}</w:tc>""";

    [Fact]
    public void EachPageHasItsOwnText()
    {
        WordProcessingPages pages = MiniDocx.Layout(Paragraph("First page.") + PageBreak + Paragraph("Second page."));

        pages.PageTexts.Count.ShouldBe(pages.Count);
        pages.PageTexts[0].ShouldContain("First page.");
        pages.PageTexts[0].ShouldNotContain("Second");
        pages.PageTexts[^1].ShouldContain("Second page.");
    }

    [Fact]
    public void ATableIsReadBetweenTheParagraphsAroundIt()
    {
        string table = $"""
            <w:tbl><w:tblPr/><w:tblGrid><w:gridCol w:w="4000"/><w:gridCol w:w="4000"/></w:tblGrid>
            <w:tr>{Cell("north")}{Cell("east")}</w:tr><w:tr>{Cell("south")}{Cell("west")}</w:tr></w:tbl>
            """;
        WordProcessingPages pages = MiniDocx.Layout(Paragraph("before") + table + Paragraph("after"));

        pages.PageTexts[0].Split('\n', StringSplitOptions.RemoveEmptyEntries)
             .ShouldBe(["before", "north", "east", "south", "west", "after"]);
    }

    [Fact]
    public void AWrappedParagraphKeepsTheBlankItsLinesBreakAt()
    {
        string sentence = string.Join(' ', Enumerable.Range(1, 60).Select(static n => $"word{n}"));

        MiniDocx.Layout(Paragraph(sentence)).PageTexts[0].Trim().ShouldBe(sentence);
    }

    [Fact]
    public void ARunningHeadIsNotPartOfThePage()
    {
        WordProcessingPages pages = MiniDocx.Layout(Paragraph("body"), header: Paragraph("running head"));

        pages.PageTexts[0].ShouldContain("body");
        pages.PageTexts[0].ShouldNotContain("running head");
    }
}
