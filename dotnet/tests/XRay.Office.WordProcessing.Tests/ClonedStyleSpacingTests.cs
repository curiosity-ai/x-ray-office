using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A paragraph after a page or column break keeps its space above when a field names its style, a built-in one,
/// by another name than <c>styles.xml</c> stores.
/// </summary>
/// <remarks>
/// Every expectation is 26.8.4.1's own result for the same document. The rule comes from
/// <c>StyleSheetTable::ApplyClonedTOCStyles</c>. <c>EHEST-SMS-Safety-Management-Manual-V2.docx</c>, whose contents
/// field lists <c>Heading 1</c> to <c>Heading 5</c>, is four pages short without it.
/// </remarks>
public sealed class ClonedStyleSpacingTests
{
    private const string PageBreak = """<w:r><w:br w:type="page"/></w:r>""";
    private const string ColumnBreak = """<w:r><w:br w:type="column"/></w:r>""";

    private const string Styles =
        """
        <w:style w:type="paragraph" w:styleId="Heading1"><w:name w:val="heading 1"/>
        <w:pPr><w:spacing w:before="480" w:after="120"/></w:pPr></w:style>
        <w:style w:type="paragraph" w:styleId="Heading2"><w:name w:val="heading 2"/>
        <w:pPr><w:spacing w:before="480" w:after="120"/></w:pPr></w:style>
        <w:style w:type="paragraph" w:styleId="MyHead"><w:name w:val="My Head"/>
        <w:pPr><w:spacing w:before="480" w:after="120"/></w:pPr></w:style>
        """;

    [Theory]
    [InlineData("""TOC \h \z \t "Heading 1;1;Heading 2;2" """, 24)]
    [InlineData("""TOC \h \z \t "Heading 1,1,Heading 2,2" """, 24)]
    [InlineData("""TOC \h \c "Figure" \t "Heading 1" """, 24)]
    [InlineData("""STYLEREF "Heading 1" \n""", 24)]
    [InlineData("STYLEREF Heading1", 24)]
    [InlineData("""TOC \h \t "heading 1;1" """, 0)] // the name as stored
    [InlineData("""TOC \o "1-3" \h \z \u""", 0)]    // names no style
    [InlineData("""STYLEREF "Heading 2" """, 0)]    // names another
    [InlineData("STYLEREF 1", 0)]
    public void AFieldNamingTheStyleBringsBackTheSpace(string instruction, double above)
        => AboveBeta(P("zero") + P(PageBreak) + Heading("beta") + Field(instruction), 12).ShouldBe(above, 0.1);

    /// <summary>Only a built-in style is copied, so one of the document's own has no space there.</summary>
    [Fact]
    public void ACustomStyleIsUnaffected()
        => AboveBeta(P("zero") + P(PageBreak) + P("beta", """<w:pStyle w:val="MyHead"/>""")
                     + Field("""STYLEREF "my head" """), 12)
            .ShouldBe(0, 0.1);

    /// <summary>A field in a header counts, though the header's own paragraphs are not changed.</summary>
    [Fact]
    public void AFieldInAHeaderCounts()
        => AboveBeta(P("zero") + P(PageBreak) + Heading("beta"), 12, Field("""STYLEREF "Heading 1" """))
            .ShouldBe(24, 0.1);

    /// <summary>Compatibility mode 15 drops the space at the top of a page anyway.</summary>
    [Fact]
    public void ModeFifteenStillHasNoneAtThePagesTop()
        => AboveBeta(P("zero") + P(PageBreak) + Heading("beta") + Contents, 15).ShouldBe(0, 0.1);

    /// <summary>
    /// A break within the paragraph gives the second part the space too, less the first part's space after.
    /// </summary>
    [Theory]
    [InlineData(PageBreak, 12)]
    [InlineData(ColumnBreak, 12)]
    [InlineData(ColumnBreak, 15)]
    public void TheSecondPartOfADividedParagraphHasItToo(string brk, int mode)
        => AboveBeta(P("zero") + Heading(R("alpha") + brk + R("beta")) + Contents, mode, columns: brk == ColumnBreak)
            .ShouldBe(18, 0.1);

    [Theory]
    [InlineData(12)]
    [InlineData(15)]
    public void AColumnBreakThatOpensAParagraphKeepsTheSpace(int mode)
    {
        AboveBeta(P("zero") + Heading(ColumnBreak + R("beta")) + Contents, mode, columns: true).ShouldBe(24, 0.1);
        AboveBeta(Heading(ColumnBreak + R("beta")) + Contents, mode, columns: true).ShouldBe(42, 0.1);
    }

    private static readonly string Contents = Field("""TOC \h \z \t "Heading 1;1" """);

    private static double AboveBeta(string body, int mode, string? header = null, bool columns = false)
    {
        WordProcessingPages pages = MiniDocx.Layout(
            body, Styles,
            $"""
             <w:compat><w:compatSetting w:name="compatibilityMode"
             w:uri="http://schemas.microsoft.com/office/word" w:val="{mode}"/></w:compat>
             """,
            columns
                ? """
                  <w:pgSz w:w="12240" w:h="15840"/>
                  <w:pgMar w:top="1440" w:right="1440" w:bottom="1440" w:left="1440"
                           w:header="720" w:footer="720" w:gutter="0"/><w:cols w:num="2" w:space="720"/>
                  """
                : null,
            header: header);

        return pages.Pages.SelectMany(page => page.Lines).First(line => pages.TextOf(line) == "beta").Top.Points;
    }

    private static string Heading(string content) => P(content, """<w:pStyle w:val="Heading1"/>""");

    private static string Field(string instruction)
        => P($"""
              <w:r><w:fldChar w:fldCharType="begin"/></w:r>
              <w:r><w:instrText xml:space="preserve"> {instruction[..5]}</w:instrText></w:r>
              <w:r><w:instrText xml:space="preserve">{instruction[5..]} </w:instrText></w:r>
              <w:r><w:fldChar w:fldCharType="separate"/></w:r><w:r><w:t>x</w:t></w:r>
              <w:r><w:fldChar w:fldCharType="end"/></w:r>
              """);

    private static string R(string text) => $"""<w:r><w:t xml:space="preserve">{text}</w:t></w:r>""";

    private static string P(string content, string properties = "")
        => $"<w:p><w:pPr>{properties}</w:pPr>{(content.StartsWith('<') ? content : R(content))}</w:p>";
}
