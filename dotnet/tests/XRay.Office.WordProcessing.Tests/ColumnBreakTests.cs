using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// <c>w:br w:type="column"</c> moves what follows to the next column, and to the next page from the last one.
/// </summary>
/// <remarks>
/// Every expectation is where 26.8.4.1 puts the same text (27.2 beta 1 agrees). It used to be read as a line break.
/// </remarks>
public sealed class ColumnBreakTests
{
    private const string Break = """<w:r><w:br w:type="column"/></w:r>""";

    private const string Sheet =
        """
        <w:pgSz w:w="12240" w:h="15840"/>
        <w:pgMar w:top="1440" w:right="1440" w:bottom="1440" w:left="1440" w:header="720" w:footer="720"/>
        """;

    private const string TwoColumns = Sheet + """<w:cols w:num="2" w:space="720"/>""";

    [Fact]
    public void TheTextIsDividedBetweenTheColumns()
        => Places(P("zero") + P(R("alpha") + Break + R("beta")) + P("gamma"), TwoColumns)
            .ShouldBe(["0.0 zero", "0.0 alpha", "0.1 beta", "0.1 gamma"]);

    [Fact]
    public void ALeadingBreakMovesTheWholeParagraph()
        => Places(P("zero") + P(Break + R("beta")) + P("gamma"), TwoColumns)
            .ShouldBe(["0.0 zero", "0.1 beta", "0.1 gamma"]);

    /// <summary>A trailing one leaves an empty line at the top of the column it opens.</summary>
    [Fact]
    public void ATrailingBreakOpensTheColumnWithAnEmptyLine()
        => Places(P("zero") + P(R("alpha") + Break) + P("gamma"), TwoColumns)
            .ShouldBe(["0.0 zero", "0.0 alpha", "0.1 ", "0.1 gamma"]);

    [Fact]
    public void TheLastColumnsBreakEndsThePage()
        => Places(P(R("a") + Break + R("b")) + P(R("c") + Break + R("d")), TwoColumns)
            .ShouldBe(["0.0 a", "0.1 b", "0.1 c", "1.0 d"]);

    [Fact]
    public void WithOneColumnItIsAPageBreak()
        => Places(P("zero") + P(R("alpha") + Break + R("beta")), Sheet)
            .ShouldBe(["0.0 zero", "0.0 alpha", "1.0 beta"]);

    [Fact]
    public void APageBreakBesideItWins()
        => Places(
                P(R("alpha") + """<w:r><w:br w:type="page"/></w:r>""" + Break + R("beta")), TwoColumns)
            .ShouldBe(["0.0 alpha", "1.0 beta"]);

    /// <summary>
    /// In a section whose columns balance, the break decides where they divide, and the text after the section
    /// starts below the taller one.
    /// </summary>
    [Fact]
    public void ABalancedSectionDividesAtTheBreak()
    {
        string body =
            P("intro", $"<w:sectPr>{Sheet}</w:sectPr>")
            + P("a") + P("b") + P(R("c") + Break + R("d"))
            + P("e", $"""<w:sectPr><w:type w:val="continuous"/>{TwoColumns}</w:sectPr>""")
            + P("after");

        Places(body, """<w:type w:val="continuous"/>""" + Sheet)
            .ShouldBe(["0.0 intro", "0.0 a", "0.0 b", "0.0 c", "0.1 d", "0.1 e", "0.0 after"]);

        LaidOutPage page = MiniDocx.Layout(body, sectionProperties: """<w:type w:val="continuous"/>""" + Sheet).Pages[0];
        page.Lines[^1].Top.ShouldBeGreaterThan(page.Lines[3].Top);
    }

    /// <summary>
    /// A section's first paragraph opened by a column break: its 40 pt above and 10 below put the text at 40
    /// in the second column, and at 70 before compatibility mode 15.
    /// </summary>
    [Theory]
    [InlineData(15, 40)]
    [InlineData(12, 70)]
    public void AnOpeningBreakKeepsTheSpaceAbove(int mode, int expected)
    {
        WordProcessingPages pages = MiniDocx.Layout(
            P(Break + R("beta"), """<w:spacing w:before="800" w:after="200"/>"""),
            settings: $"""
                       <w:compat><w:compatSetting w:name="compatibilityMode"
                       w:uri="http://schemas.microsoft.com/office/word" w:val="{mode}"/></w:compat>
                       """,
            sectionProperties: TwoColumns);

        PlacedLine beta = pages.Pages[0].Lines[^1];
        beta.Column.ShouldBe(1);
        beta.Top.Points.ShouldBe(expected, 0.1);
    }

    /// <summary>
    /// A second section in columns on the same page has columns of its own: its break reaches the second of
    /// them although the section above already put text there.
    /// </summary>
    [Fact]
    public void ABreakInALaterSectionOfThePageStaysOnIt()
    {
        const string continuous = """<w:type w:val="continuous"/>""";
        const string end = "<w:sectPr>" + continuous + TwoColumns + "</w:sectPr>";

        Places(
                P("one") + P(Break + R("two")) + P("three", end)
                + P("four") + P(Break + R("five")) + P("six", end) + P("seven"),
                continuous + Sheet)
            .ShouldBe(["0.0 one", "0.1 two", "0.1 three", "0.0 four", "0.1 five", "0.1 six", "0.0 seven"]);
    }

    private static List<string> Places(string body, string section)
    {
        WordProcessingPages pages = MiniDocx.Layout(body, sectionProperties: section);
        return
        [
            .. pages.Pages.SelectMany(
                (page, index) => page.Lines.Select(line => $"{index}.{line.Column} {pages.TextOf(line)}")),
        ];
    }

    private static string R(string text) => $"""<w:r><w:t xml:space="preserve">{text}</w:t></w:r>""";

    private static string P(string content, string properties = "")
        => $"<w:p><w:pPr>{properties}</w:pPr>{(content.StartsWith('<') ? content : R(content))}</w:p>";
}
