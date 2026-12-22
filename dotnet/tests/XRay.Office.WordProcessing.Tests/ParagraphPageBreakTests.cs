using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A page break inside a paragraph ends the page there: what stands before it stays, and what follows starts the
/// next page as a paragraph without the first one's label, space above or first-line indent.
/// </summary>
/// <remarks>
/// Every expectation is 26.8.4.1's own result for the same document (27.2 beta 1 agrees), to the point. The whole
/// paragraph used to move to the next page.
/// </remarks>
public sealed class ParagraphPageBreakTests
{
    private const string Break = """<w:r><w:br w:type="page"/></w:r>""";

    private const string Styles =
        """
        <w:style w:type="paragraph" w:styleId="S"><w:name w:val="S"/>
        <w:pPr><w:spacing w:before="400" w:after="400"/><w:ind w:firstLine="500"/></w:pPr></w:style>
        """;

    private const string Numbering =
        """
        <w:abstractNum w:abstractNumId="0"><w:lvl w:ilvl="0"><w:start w:val="1"/><w:numFmt w:val="decimal"/>
        <w:lvlText w:val="%1."/><w:pPr><w:ind w:left="720" w:hanging="360"/></w:pPr></w:lvl></w:abstractNum>
        <w:num w:numId="1"><w:abstractNumId w:val="0"/></w:num>
        """;

    [Fact]
    public void TheTextIsDividedAtTheBreak()
        => Texts(P("zero") + P(R("alpha") + Break + R("beta")) + P("gamma"))
            .ShouldBe(["zero|alpha", "beta|gamma"]);

    [Fact]
    public void EachBreakStartsAPageAndAdjacentOnesAreOne()
    {
        Texts(P("zero") + P(R("a") + Break + R("b") + Break + R("c")) + P("gamma"))
            .ShouldBe(["zero|a", "b", "c|gamma"]);
        Texts(P("zero") + P(R("a") + Break + Break + R("b")) + P("gamma"))
            .ShouldBe(["zero|a", "b|gamma"]);
    }

    [Fact]
    public void ABreakAtEitherEndDividesNothing()
    {
        Texts(P("zero") + P(R("alpha") + Break) + P("gamma")).ShouldBe(["zero|alpha", "gamma"]);
        Texts(P("zero") + P(Break + R("beta")) + P("gamma")).ShouldBe(["zero", "beta|gamma"]);
        Texts(P("zero") + P(Break) + P("gamma")).ShouldBe(["zero|", "gamma"]);
    }

    /// <summary>Nothing stands before the break, but the page it ends is still one of the document's.</summary>
    [Fact]
    public void ALeadingBreakInASectionsFirstParagraphLeavesAnEmptyPage()
        => Texts(P(Break + R("beta")) + P("gamma")).ShouldBe(["", "beta|gamma"]);

    [Fact]
    public void ABreakInATableDoesNothing()
    {
        Texts(P("zero") + Cell(P(R("alpha") + Break + R("beta"))) + P("gamma")).Count.ShouldBe(1);
        Texts(P("zero") + Cell(P(R("alpha") + Break)) + P("gamma")).Count.ShouldBe(1);
    }

    [Fact]
    public void TheSecondPartHasNoSpaceAboveAndNoFirstLineIndent()
    {
        WordProcessingPages pages = MiniDocx.Layout(
            P("zero") + P(R("alpha") + Break + R("beta"), """<w:pStyle w:val="S"/>""") + P("gamma"), Styles);

        PageParagraph first = Block(pages, 0, 1);
        PageParagraph second = Block(pages, 1, 0);

        first.Format.FirstLineIndent.Points.ShouldBe(25);
        first.Format.SpaceBefore.Points.ShouldBe(20);
        second.Format.FirstLineIndent.Points.ShouldBe(0);
        second.Format.SpaceBefore.Points.ShouldBe(0);
        second.Format.SpaceAfter.Points.ShouldBe(20);
    }

    /// <summary>
    /// So has the paragraph after a trailing break, and a section's first one opened by a break, in either mode.
    /// </summary>
    [Theory]
    [InlineData(12)]
    [InlineData(15)]
    public void NothingAfterATrailingOrOpeningBreakHasSpaceAbove(int mode)
    {
        foreach (string body in new[]
                 {
                     P(R("alpha") + Break) + P("beta", """<w:pStyle w:val="S"/>"""),
                     P(Break + R("beta"), """<w:pStyle w:val="S"/>"""),
                 })
        {
            WordProcessingPages pages = MiniDocx.Layout(body, Styles, Mode(mode));

            pages.Pages.Count.ShouldBe(2);
            pages.Pages[1].Lines[0].Top.Points.ShouldBe(0, 0.1);
        }
    }

    /// <summary>A leading break elsewhere keeps the space before compatibility mode 15.</summary>
    [Fact]
    public void ALeadingBreakKeepsTheSpaceInAnOlderMode()
        => MiniDocx.Layout(P("zero") + P(Break + R("beta"), """<w:pStyle w:val="S"/>"""), Styles, Mode(12))
            .Pages[1].Lines[0].Top.Points.ShouldBe(20, 0.1);

    private static string Mode(int mode)
        => $"""
            <w:compat><w:compatSetting w:name="compatibilityMode"
            w:uri="http://schemas.microsoft.com/office/word" w:val="{mode}"/></w:compat>
            """;

    [Fact]
    public void TheSecondPartOfAListItemIsNotNumbered()
    {
        const string Item = """<w:numPr><w:ilvl w:val="0"/><w:numId w:val="1"/></w:numPr>""";
        WordProcessingPages pages = MiniDocx.Layout(
            P("zero", Item) + P(R("alpha") + Break + R("beta"), Item) + P("gamma", Item), numbering: Numbering);

        Block(pages, 0, 1).Label?.Text.ShouldBe("2.");
        Block(pages, 1, 0).Label.ShouldBeNull();
        Block(pages, 1, 0).Format.StartIndent.Points.ShouldBe(0);
        Block(pages, 1, 1).Label?.Text.ShouldBe("3.");
    }

    [Fact]
    public void RunFormattingStaysOnItsOwnText()
    {
        WordProcessingPages pages = MiniDocx.Layout(
            P(R("plain ")
              + """<w:r><w:rPr><w:sz w:val="40"/></w:rPr><w:t>big</w:t><w:br w:type="page"/><w:t>larger</w:t></w:r>"""
              + R(" plain")));

        PageRun[] big = [.. Block(pages, 1, 0).Runs.Where(run => run.EmSize.Points == 20)];
        big.Length.ShouldBe(1);
        (big[0].Start, big[0].Length).ShouldBe((0, 6));
        Block(pages, 0, 0).Runs.Where(run => run.EmSize.Points == 20).Sum(run => run.Length).ShouldBe(3);
    }

    /// <summary>Two parts of one bordered paragraph are each a box, since a page stands between them.</summary>
    [Fact]
    public void BothPartsKeepTheirBorders()
    {
        const string Boxed =
            """
            <w:pBdr><w:top w:val="single" w:sz="8" w:space="1" w:color="FF0000"/>
            <w:bottom w:val="single" w:sz="8" w:space="1" w:color="FF0000"/></w:pBdr>
            """;
        WordProcessingPages pages = MiniDocx.Layout(P(R("alpha") + Break + R("beta"), Boxed));

        Block(pages, 0, 0).Borders?.Bottom.ShouldNotBeNull();
        Block(pages, 1, 0).Borders?.Top.ShouldNotBeNull();
    }

    private static List<string> Texts(string body)
    {
        WordProcessingPages pages = MiniDocx.Layout(body);
        return [.. pages.Pages.Select(page => string.Join('|', page.Lines.Select(pages.TextOf)))];
    }

    private static PageParagraph Block(WordProcessingPages pages, int page, int line)
        => (PageParagraph)pages.Blocks[pages.Pages[page].Lines[line].ParagraphIndex];

    private static string R(string text) => $"""<w:r><w:t xml:space="preserve">{text}</w:t></w:r>""";

    private static string P(string content, string properties = "")
        => $"<w:p><w:pPr>{properties}</w:pPr>{(content.StartsWith('<') ? content : R(content))}</w:p>";

    private static string Cell(string content)
        => $"<w:tbl><w:tblGrid><w:gridCol w:w=\"9000\"/></w:tblGrid><w:tr><w:tc>{content}</w:tc></w:tr></w:tbl>";
}
