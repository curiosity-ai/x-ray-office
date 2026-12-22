using XRay.Office.Core.Documents;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>A formula on a slide that has no picture beside it is laid out over its shape.</summary>
public sealed class SlideFormulaTests
{
    private const string Formula =
        """
        <a14:m xmlns:a14="http://schemas.microsoft.com/office/drawing/2010/main" xmlns:m="http://schemas.openxmlformats.org/officeDocument/2006/math">
        <m:oMathPara><m:oMath><m:f><m:num><m:r><m:t>a</m:t></m:r></m:num><m:den><m:r><m:t>b</m:t></m:r></m:den></m:f></m:oMath></m:oMathPara></a14:m>
        """;

    [Fact]
    public void AShapeThatHoldsNothingElseIsTheFormula()
    {
        PlacedDrawingSink sink = Draw(Shape($"<a:p>{Formula}</a:p>"), "deck.pptx");

        sink.Runs.Select(run => run.Run.Text).ShouldBe(["a", "b"]);
        
        // The slide's ground, and the bar.
        sink.Fills.Count.ShouldBe(2);
        sink.Fills[1].Bounds.Width.Points.ShouldBeInRange(80, 100);
        sink.Runs[0].Origin.Y.Points.ShouldBeInRange(60, 90);
        sink.Runs[1].Origin.Y.Points.ShouldBeInRange(100, 130);
    }

    /// <summary>LibreOffice drops the formula and keeps the text.</summary>
    [Fact]
    public void AFormulaBesideTextIsNotDrawn()
        => string.Concat(Draw(Shape($"<a:p><a:r><a:t>text</a:t></a:r>{Formula}</a:p>"), "deck.pptx")
            .Runs.Select(run => run.Run.Text)).ShouldBe("text");

    [Fact]
    public void AnOdpFrameWithoutAPictureIsTheFormula()
    {
        using MemoryStream package = OdfFormulaPackage.Write(
            "presentation",
            "<office:body><office:presentation><draw:page draw:name=\"p\">"
            + OdfFormulaPackage.Frame("svg:x=\"2cm\" svg:y=\"2cm\" svg:width=\"4cm\" svg:height=\"2cm\"")
            + "</draw:page></office:presentation></office:body>",
            "<mfrac><mi>a</mi><mi>b</mi></mfrac>");

        PlacedDrawingSink sink = Draw(package.ToArray(), "deck.odp");
        sink.Runs.Select(run => run.Run.Text).ShouldBe(["a", "b"]);
        sink.Runs[0].Origin.X.Points.ShouldBeInRange(57, 170);
    }

    private static byte[] Shape(string paragraphs)
        => SyntheticSlide.Write(
            SyntheticSlide.Shape(SyntheticSlide.Transform(50, 50, 100, 80), text: SyntheticSlide.Body(paragraphs)));

    private static PlacedDrawingSink Draw(byte[] deck, string name)
    {
        using DocumentSource source = DocumentSource.FromBytes(deck, name);
        using IDocument document = new PresentationReader().Read(source);
        PlacedDrawingSink sink = new();
        ((IPaginatedDocument)document).Layout()[0].Draw(sink);
        return sink;
    }
}
