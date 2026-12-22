using XRay.Office.Core.Documents;
using XRay.Office.TestKit;
using XRay.Office.Text.Fonts;
using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests.Formulas;

/// <summary>
/// A formula an <c>.odt</c> embeds without a picture is laid out, fills its frame, and stands in the middle of its
/// line with its margins.
/// </summary>
/// <remarks>The positions are LibreOffice 26.8.4.1's, read off its PDF of the same package.</remarks>
public sealed class OdtFormulaTests
{
    private static readonly string Formula = OdfFormulaPackage.Frame(
        "draw:style-name=\"f\" text:anchor-type=\"as-char\" svg:width=\"2cm\" svg:height=\"1.5cm\"");

    private static readonly string Content =
        $"""
        <office:font-face-decls><style:font-face style:name="S" svg:font-family="'Liberation Serif'"/></office:font-face-decls>
        <office:automatic-styles>
        <style:style style:name="P" style:family="paragraph"><style:text-properties style:font-name="S" fo:font-size="12pt"/></style:style>
        <style:style style:name="f" style:family="graphic"><style:graphic-properties fo:margin-left="0.2cm" fo:margin-right="0.2cm" fo:margin-top="0cm" fo:margin-bottom="0cm" style:vertical-pos="middle" style:vertical-rel="text"/></style:style>
        </office:automatic-styles>
        <office:body><office:text><text:p text:style-name="P">one {Formula} two</text:p><text:p text:style-name="P">three {Formula}</text:p><text:p text:style-name="P">{Formula}</text:p><text:p text:style-name="P">four</text:p></office:text></office:body>
        """;

    [Fact]
    public void ItStandsWhereLibreOfficePutsIt()
    {
        if (!SystemFontIndex.Shared.Has("Liberation Serif")) Assert.Skip("Liberation Serif is not installed.");

        List<(string, double, double)> expected =
        [
            ("a", 92.06, 72.70), ("b", 91.74, 95.22),
            ("a", 98.43, 115.20), ("b", 98.11, 137.72),
            ("a", 71.67, 157.70), ("b", 71.35, 180.22),
        ];
        PlacedDrawingSink sink = new();
        WordProcessingPages pages = Layout();
        pages[0].Draw(sink);

        List<(string Text, double X, double Y)> formulas =
            [.. sink.Runs.Where(run => run.Run.Text is "a" or "b")
                .Select(run => (run.Run.Text!, run.Origin.X.Points, run.Origin.Y.Points))];
        formulas.Count.ShouldBe(expected.Count);
        foreach (((string text, double x, double y), (string wanted, double left, double baseline)) in formulas.Zip(expected))
        {
            text.ShouldBe(wanted);
            x.ShouldBe(left, 0.25);
            y.ShouldBe(baseline, 0.25);
        }

        sink.Runs.Single(run => run.Run.Text == "four").Origin.Y.Points.ShouldBe(195.40, 0.1);
    }

    [Fact]
    public void ItsCharactersCanBeQuoted()
        => Layout().Paragraphs.First().ReadableText.ShouldBe("one ab two");

    private static WordProcessingPages Layout()
    {
        using MemoryStream package =
            OdfFormulaPackage.Write("text", Content, "<mfrac><mi>a</mi><mi>b</mi></mfrac>");
        using DocumentSource source = DocumentSource.FromStream(package, "formula.odt");
        using IDocument document = new WordProcessingReader().Read(source);
        return (WordProcessingPages)((IPaginatedDocument)document).Layout();
    }
}
