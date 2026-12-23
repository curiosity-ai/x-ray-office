using XRay.Office.Core;
using XRay.Office.Core.Documents;
using XRay.Office.Core.Formats;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Presentations.Layout;
using XRay.Office.Presentations.OpenDocument;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// An OpenDocument drawing, which is read as a deck of pages and differs from one in what its
/// shapes and their text do.
/// </summary>
/// <remarks>
/// The positions are LibreOffice 26.8.4.1's own, read out of its PDF of the same two files;
/// <c>OdgDrawingComparisonTests</c> in the fidelity project compares the whole pages with it.
/// </remarks>
public class OdgDrawingTests
{
    private const string Text = "odg-text-and-fills.fodg";
    private const string Lines = "odg-connectors.fodg";

    private static PlacedShape Saying(LaidOutSlide page, string words) => page.Shapes.First(
        shape => shape.Text is { } text
            && string.Concat(text.Runs.Select(run => run.Run.Text)).Contains(words, StringComparison.Ordinal));

    private static bool Says(LaidOutSlide page, string words) => page.Shapes.Any(
        shape => shape.Text is { } text
            && string.Concat(text.Runs.Select(run => run.Run.Text)).Contains(words, StringComparison.Ordinal));

    private static double Baseline(PlacedText text, string words)
        => ShapeTransform.Apply(
            text.Transform,
            text.Runs.First(run => run.Run.Text!.Contains(words, StringComparison.Ordinal)).Run.Origin).Y.Points;

    [Theory]
    [InlineData("drawing-odg.odg", DocumentFormat.Odg)]
    [InlineData("drawing-otg.otg", DocumentFormat.Otg)]
    [InlineData("drawing-fodg.fodg", DocumentFormat.Fodg)]
    public void EveryVariantReadsThroughTheSamePath(string name, DocumentFormat expected)
    {
        using IDocument document = new PresentationReader().Read(DocumentSource.FromFile(Corpus.Require(name)));

        document.Format.ShouldBe(expected);
        document.Content.GetText().ShouldContain("Drawing sample");

        LaidOutSlide page = FeatureDeck.Slide(name, 0);
        page.Size.Width.Millimetres.ShouldBe(210, 0.1);
        page.Size.Height.Millimetres.ShouldBe(297, 0.1);

        // Two shapes and the connector between them.
        page.Shapes.Count(shape => shape.Line is not null).ShouldBe(3);
    }

    /// <summary>A run that leaves its colour open is white on a dark fill, and one that does not is not.</summary>
    [Fact]
    public void TextTakesTheColourItsGroundAsksFor()
    {
        LaidOutSlide page = FeatureDeck.Slide(Text, 0);

        IReadOnlyList<PlacedGlyphRun> dark = Saying(page, "white").Text!.Runs;
        dark.First(run => run.Run.Text!.Contains("white", StringComparison.Ordinal)).Colour.ShouldBe(Colour.White);
        dark.First(run => run.Run.Text!.Contains("red", StringComparison.Ordinal))
            .Colour.ShouldBe(new Colour(255, 0, 0));
        Saying(page, "first").Text!.Runs[0].Colour.ShouldBe(Colour.Black);
    }

    /// <summary>A blank paragraph is a line high, though none of its characters says how high.</summary>
    [Fact]
    public void ABlankParagraphKeepsItsLine()
    {
        PlacedText text = Saying(FeatureDeck.Slide(Text, 0), "first").Text!;

        (Baseline(text, "third") - Baseline(text, "first")).ShouldBe(26.87, 0.05);
    }

    /// <summary>
    /// Text that is stretched fills the shape both ways, whatever size it states.
    /// </summary>
    [Fact]
    public void StretchedTextFillsItsShape()
    {
        PlacedText text = Saying(FeatureDeck.Slide(Text, 0), "wide").Text!;

        // 8 by 2 cm less a millimetre on every side, over one line of 12 pt Liberation Sans that is
        // 24.71 pt wide and 13.435 high.
        text.Transform.A.ShouldBe(221.1 / 24.71, 0.02);
        text.Transform.D.ShouldBe(51.02 / 13.435, 0.02);
    }

    /// <summary>
    /// The view settings of a drawing switch a layer off, by its place in the list of layers.
    /// </summary>
    [Fact]
    public void ALayerThatIsNotPrintedIsNotDrawn()
    {
        LaidOutSlide page = FeatureDeck.Slide(Text, 0);

        Says(page, "printed").ShouldBeTrue();
        Says(page, "unprinted").ShouldBeFalse();
    }

    [Fact]
    public void AFrameGrowsToItsWordsWhenItsStyleSaysSo()
    {
        LaidOutSlide page = FeatureDeck.Slide(Text, 0);

        // Two lines and a millimetre above and below, where the file states 6 mm.
        Saying(page, "this frame").Bounds.Height.Points.ShouldBe(32.55, 0.1);
        Saying(page, "first").Bounds.Height.Millimetres.ShouldBe(30, 0.01);
    }

    /// <summary>A square gradient that is turned starts from a square that still covers the shape.</summary>
    [Fact]
    public void ATurnedSquareGradientCoversItsShape()
    {
        GradientPaint paint = FeatureDeck.Slide(Text, 0).Shapes
            .Select(shape => shape.Fill).OfType<GradientPaint>().ShouldHaveSingleItem();

        DocRect frame = paint.Frame.ShouldNotBeNull();
        frame.Width.Millimetres.ShouldBe(60 * (Math.Cos(Math.PI / 6) + 0.5), 0.1);
        frame.Height.ShouldBe(frame.Width);
        paint.Transform.B.ShouldNotBe(0);
    }

    /// <summary>Every connector of the page has a line, whether or not the file states its path.</summary>
    [Fact]
    public void ConnectorsAreRoutedBetweenTheirShapes()
    {
        LaidOutSlide page = FeatureDeck.Slide(Lines, 0);

        // A's right side to B's top: along, then down.
        GraphicsPath route = page.Shapes.Last(shape => shape.Line is not null && shape.Fill is null
            && Math.Abs(shape.Bounds.Left.Millimetres - 40) < 0.1
            && Math.Abs(shape.Bounds.Bottom.Millimetres - 30) < 0.1).Outline;

        route.Commands.Select(command => (
                Math.Round(command.Point.X.Millimetres, 1), Math.Round(command.Point.Y.Millimetres, 1)))
            .ShouldBe([(40.0, 17.5), (85.0, 17.5), (85.0, 30.0)]);
    }

    /// <summary>
    /// The routing itself, in LibreOffice's units: out of the right of one box into the left of the
    /// other, turning half way.
    /// </summary>
    [Fact]
    public void ARouteTurnsHalfWayBetweenTwoBoxes()
    {
        OdpConnectorRouting.Box a = new(0, 0, 1000, 1000), b = new(3000, 2000, 4000, 3000);

        IReadOnlyList<OdpConnectorRouting.Node> route = OdpConnectorRouting.Route(
            OdpConnectorRouting.Kind.Orthogonal,
            new([(new(1000, 500), OdpConnectorRouting.Escape.Right)], a, a, 500, 500),
            new([(new(3000, 2500), OdpConnectorRouting.Escape.Left)], b, b, 500, 500),
            [], ooxmlCurve: false);

        route.Select(node => (node.At.X, node.At.Y))
            .ShouldBe([(1000, 500), (2000, 500), (2000, 2500), (3000, 2500)]);
        route.ShouldAllBe(node => !node.IsControl);
    }
}
