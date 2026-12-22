using XRay.Office.Core.Documents;
using XRay.Office.Core.Extraction;
using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// <c>w:ilvl w:val="9"</c>, one past the last level, takes a paragraph out of the list its <c>w:numId</c> names.
/// </summary>
/// <remarks>
/// Both 26.8.4.1 and 27.2 beta 1 draw it with neither label nor list indent and leave the count alone, and read a
/// level further out as the first. See 18d836b3ed1.
/// </remarks>
public sealed class UnnumberedListLevelTests
{
    private const string Numbering =
        """
        <w:abstractNum w:abstractNumId="0">
        <w:lvl w:ilvl="0"><w:start w:val="1"/><w:numFmt w:val="decimal"/><w:lvlText w:val="%1."/>
        <w:pPr><w:ind w:left="720" w:hanging="360"/></w:pPr></w:lvl>
        <w:lvl w:ilvl="8"><w:start w:val="1"/><w:numFmt w:val="decimal"/><w:lvlText w:val="%9)"/>
        <w:pPr><w:ind w:left="6480" w:hanging="360"/></w:pPr></w:lvl>
        </w:abstractNum><w:num w:numId="1"><w:abstractNumId w:val="0"/></w:num>
        """;

    private static readonly string Body = Item(0) + Item(9) + Item(10) + Item(8);

    [Fact]
    public void LevelNineDrawsNoLabelAndNoIndent()
    {
        WordProcessingPages pages = MiniDocx.Layout(Body, numbering: Numbering);

        List<PageParagraph> read = [.. pages.Pages[0].Lines
            .Select(line => (PageParagraph)pages.Blocks[line.ParagraphIndex])];

        read.Select(paragraph => paragraph.Label?.Text).ShouldBe(["1.", null, "2.", "1)"]);
        read[1].Format.StartIndent.Points.ShouldBe(0);
    }

    [Fact]
    public void LevelNineIsNotExtractedAsAListItem()
    {
        using MemoryStream package = MiniDocx.Build(Body, numbering: Numbering);
        using DocumentSource source = DocumentSource.FromStream(package, "level.docx");
        using IDocument document = new WordProcessingReader().Read(source);

        document.Content.Children.OfType<ContentSection>().First().Children.OfType<ContentParagraph>()
            .Select(paragraph => (paragraph.ListLevel, paragraph.ListMarker))
            .ShouldBe([(0, "1."), (null, null), (0, "2."), (8, "1)")]);
    }

    private static string Item(int level)
        => $"""
            <w:p><w:pPr><w:numPr><w:ilvl w:val="{level}"/><w:numId w:val="1"/></w:numPr></w:pPr>
            <w:r><w:t>x</w:t></w:r></w:p>
            """;
}
