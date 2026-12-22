using System.Text;
using XRay.Office.TestKit;
using XRay.Office.Text.Fonts;
using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests.Formulas;

/// <summary>
/// A formula is one object of its line: where it stands, the room it takes and how it is aligned.
/// </summary>
/// <remarks>
/// The positions are LibreOffice 26.8.4.1's own, read off its PDF of the same package: the left edge of a text
/// and its baseline, in points from the page's top left corner.
/// </remarks>
public sealed class DocxFormulaLayoutTests
{
    private const string Body =
        """
        <w:p><w:r><w:t xml:space="preserve">one </w:t></w:r><m:oMath><m:r><m:t>x</m:t></m:r></m:oMath><w:r><w:t xml:space="preserve"> two</w:t></w:r></w:p>
        <w:p><w:r><w:t xml:space="preserve">three </w:t></w:r><m:oMath><m:f><m:num><m:r><m:t>a</m:t></m:r></m:num><m:den><m:r><m:t>b</m:t></m:r></m:den></m:f></m:oMath><w:r><w:t xml:space="preserve"> four</w:t></w:r></w:p>
        <w:p><m:oMathPara><m:oMath><m:f><m:num><m:r><m:t>c</m:t></m:r></m:num><m:den><m:r><m:t>d</m:t></m:r></m:den></m:f></m:oMath></m:oMathPara></w:p>
        <w:p><w:pPr><w:jc w:val="right"/></w:pPr><m:oMathPara><m:oMathParaPr><m:jc m:val="left"/></m:oMathParaPr><m:oMath><m:r><m:t>p</m:t></m:r></m:oMath></m:oMathPara></w:p>
        <w:p><m:oMathPara><m:oMathParaPr><m:jc m:val="right"/></m:oMathParaPr><m:oMath><m:r><m:t>q</m:t></m:r></m:oMath></m:oMathPara></w:p>
        <w:p><m:oMathPara><m:oMath><m:r><m:t>u</m:t></m:r></m:oMath><m:oMath><m:r><m:t>v</m:t></m:r></m:oMath></m:oMathPara></w:p>
        <w:p><w:r><w:t>five</w:t></w:r></w:p>
        <w:p><w:pPr><w:jc w:val="both"/></w:pPr><w:r><w:t xml:space="preserve">six seven eight </w:t></w:r><m:oMath><m:f><m:num><m:r><m:t>ghk</m:t></m:r></m:num><m:den><m:r><m:t>m</m:t></m:r></m:den></m:f></m:oMath><w:r><w:t xml:space="preserve"> nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen</w:t></w:r></w:p>
        """;

    private static readonly Lazy<List<(string Text, double Left, double Baseline)>> Drawn = new(() => Draw(Body));

    [Theory]
    [InlineData("one ", 72.1, 82.49)]
    [InlineData("x", 92.25, 82.75)]
    [InlineData("three ", 72.1, 103.44)]
    [InlineData("a", 100.05, 96.21)]
    [InlineData("b", 100.0, 111.26)]
    [InlineData("c", 303.29, 124.65)]
    [InlineData("d", 302.84, 139.75)]
    [InlineData("p", 73.35, 153.15)]
    [InlineData("q", 533.65, 166.53)]
    [InlineData("u", 299.75, 181.86)]
    [InlineData("five", 72.1, 196.89)]
    [InlineData("ghk", 150.4, 210.61)]
    [InlineData("nineteen", 72.1, 238.79)]
    public void AFormulaStandsWhereLibreOfficePutsIt(string text, double left, double baseline)
    {
        RequireFonts();

        (_, double x, double y) = Drawn.Value.Single(run => run.Text == text);
        x.ShouldBe(left, 0.35);
        y.ShouldBe(baseline, 0.12);
    }

    /// <summary>The pictures of a page are drawn after its text.</summary>
    [Fact]
    public void TheTextLayerHoldsTheFormulasCharacters()
        => string.Concat(Drawn.Value.Select(run => run.Text)).ShouldEndWith("xabcdpquvghkm");

    /// <summary>A line is never broken inside a formula, though a text as long would be.</summary>
    [Fact]
    public void AFormulaIsNotBroken()
    {
        string words = string.Concat(Enumerable.Repeat("word ", 17));
        List<(string Text, double Left, double Baseline)> runs = Draw(
            $"""<w:p><w:r><w:t xml:space="preserve">{words}</w:t></w:r><m:oMath><m:r><m:t>abcdefgh=</m:t></m:r><m:r><m:t>ijklmnop</m:t></m:r></m:oMath></w:p>""");

        List<(string Text, double Left, double Baseline)> formula =
            [.. runs.Where(run => !run.Text.Contains("word", StringComparison.Ordinal))];
        formula.Select(run => run.Baseline).Distinct().Count().ShouldBe(1);
        formula[0].Left.ShouldBe(72, 1);
        formula[0].Baseline.ShouldBeGreaterThan(runs[0].Baseline + 10);
    }

    [Fact]
    public void AFormulaInAHeadingIsWrittenOutInTheOutline()
    {
        WordProcessingPages pages = MiniDocx.Layout(Math(
            """<w:p><w:r><w:t xml:space="preserve">About </w:t></w:r><m:oMath><m:f><m:num><m:r><m:t>a</m:t></m:r></m:num><m:den><m:r><m:t>b</m:t></m:r></m:den></m:f></m:oMath></w:p>"""));

        pages.Paragraphs.First().Text.ShouldBe("About \u0001");
        pages.Paragraphs.First().ReadableText.ShouldBe("About a/b");
    }

    /// <summary>One nested too deeply to be laid out is still written, as a line of text.</summary>
    [Fact]
    public void AFormulaThatCannotBeLaidOutIsText()
    {
        StringBuilder formula = new("<m:r><m:t>deep</m:t></m:r>");
        for (int depth = 0; depth < 250; depth++) formula.Insert(0, "<m:rad><m:e>").Append("</m:e></m:rad>");

        MiniDocx.Layout(Math($"<w:p><m:oMath>{formula}</m:oMath></w:p>")).Paragraphs.First().Text.ShouldNotContain("\u0001");
    }

    /// <summary>A stack overflow cannot be caught, so a formula from a hostile file must not cause one.</summary>
    [Theory]
    [InlineData("<m:f><m:num>", "</m:num><m:den/></m:f>")]
    [InlineData("<m:rad><m:e>", "</m:e></m:rad>")]
    [InlineData("<m:sSup><m:e>", "</m:e><m:sup/></m:sSup>")]
    [InlineData("<m:d><m:e>", "</m:e></m:d>")]
    public void AFormulaNestedVeryDeeplyIsNotFollowed(string open, string close)
    {
        string nested = string.Concat(Enumerable.Repeat(open, 5000)) + "<m:r><m:t>x</m:t></m:r>"
            + string.Concat(Enumerable.Repeat(close, 5000));
        Exception? failure = null;
        Thread thread = new(
            () => failure = Record.Exception(
                () => Draw($"<w:p><w:r><w:t>before</w:t></w:r><m:oMath>{nested}</m:oMath></w:p>")
                    .ShouldContain(run => run.Text.StartsWith("before"))),
            maxStackSize: 1024 * 1024);
        thread.Start();
        thread.Join();
        failure.ShouldBeNull();
    }

    private static string Math(string body)
        => body.Replace(
            "<w:p>",
            "<w:p xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\">",
            StringComparison.Ordinal);

    private static List<(string Text, double Left, double Baseline)> Draw(string body)
    {
        PlacedDrawingSink sink = new();
        WordProcessingPages pages = MiniDocx.Layout(Math(body));
        pages[0].Draw(sink);
        return [.. sink.Runs.Select(run => (run.Run.Text ?? "", run.Origin.X.Points, run.Origin.Y.Points))];
    }

    private static void RequireFonts()
    {
        foreach (string family in new[] { "Carlito", "Liberation Serif" })
        {
            if (!SystemFontIndex.Shared.Has(family)) Assert.Skip($"{family} is not installed.");
        }
    }
}
