using XRay.Office.MsBinary.Records;
using XRay.Office.Presentations.Layout;
using XRay.Office.Presentations.MsBinary;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// Where the words after a tab go, in the three formats that have slides.
/// </summary>
/// <remarks>
/// Every position is LibreOffice 26.8.4.1's own, read off its PDF of the same paragraphs. A stop
/// is measured from the paragraph's margin, except in a paragraph with a bullet, whose stops are
/// measured from the edge of the text.
/// </remarks>
public class SlideStatedTabStopTests
{
    private const string Bullet = "<a:buFont typeface=\"Arial\"/><a:buChar char=\"\u2022\"/>";

    private static string Stop(double at, string alignment = "l")
        => $"<a:tab pos=\"{SyntheticSlide.Emu(at)}\" algn=\"{alignment}\"/>";

    private static double[] Starts(LaidOutSlide slide)
        => [.. slide.Shapes.Where(shape => shape.Text is not null)
            .SelectMany(shape => shape.Text!.Runs)
            .Select(run => Math.Round(run.Run.Origin.X.Points - 20, 1))];

    private static double[] Starts(string attributes, string properties, string text)
        => Starts(SyntheticSlide.LayOut(SyntheticSlide.Shape(
            SyntheticSlide.Transform(20, 20, 600, 30),
            text: SyntheticSlide.Body(
                $"<a:p><a:pPr {attributes}>{properties}</a:pPr><a:r><a:rPr lang=\"en-US\" sz=\"1200\"/><a:t>{text}</a:t></a:r></a:p>"))));

    [Theory]
    [InlineData("", 0, 100, 250)]
    [InlineData("marL=\"457200\"", 36, 136, 286)]
    public void AParagraphsOwnStopsAreMeasuredFromItsMargin(string attributes, double x, double y, double z)
        => Starts(attributes, $"<a:tabLst>{Stop(100)}{Stop(250)}</a:tabLst>", "x\ty\tz").ShouldBe([x, y, z], 0.2);

    [Fact]
    public void ABulletedParagraphsStopsAreMeasuredFromTheEdgeOfTheText()
        => Starts(
                "marL=\"457200\" indent=\"-457200\"",
                $"{Bullet}<a:tabLst>{Stop(100)}{Stop(250)}</a:tabLst>", "x\ty\tz")
            .ShouldBe([0, 36, 100, 250], 0.2);

    /// <summary>A list in any order is a list in order, and past its end the default stops go on.</summary>
    [Fact]
    public void StopsAreTakenInOrderAndTheDefaultOnesFollowThem()
        => Starts("", $"<a:tabLst>{Stop(400)}{Stop(100)}</a:tabLst>", "x\ty\tz\tw")
            .ShouldBe([0, 100, 400, 432], 0.2);

    /// <summary>
    /// A stop past the area's edge is taken at the edge less the indent, which leaves the word after
    /// it that much room; one inside the area stays where it is.
    /// </summary>
    [Theory]
    [InlineData("", 700, 564)]
    [InlineData(Bullet, 700, 564)]
    [InlineData("", 500, 536)]
    public void AStopPastTheEdgeIsBroughtBackOntoTheLine(string bullet, double stop, double expected)
    {
        double[] starts = Starts(
            bullet.Length > 0 ? "marL=\"457200\" indent=\"-457200\"" : "marL=\"457200\"",
            $"{bullet}<a:tabLst>{Stop(stop)}</a:tabLst>", "x\ty");

        starts[^2].ShouldBe(36, 0.2);
        starts[^1].ShouldBe(expected, 0.2);
    }

    /// <summary>A tab at the end of the text, whose stop is past the edge, does not push the word before it down.</summary>
    [Fact]
    public void ATrailingTabDoesNotWrapTheWordBeforeIt()
        => SyntheticSlide.LayOut(SyntheticSlide.Shape(
                SyntheticSlide.Transform(20, 20, 600, 30),
                text: SyntheticSlide.Body(
                    $"<a:p><a:pPr><a:tabLst>{Stop(700)}</a:tabLst></a:pPr>"
                    + "<a:r><a:rPr lang=\"en-US\" sz=\"1200\"/><a:t>some words\t</a:t></a:r></a:p>")))
            .Shapes[0].Text!.Runs.Select(run => run.Run.Origin.Y).Distinct().Count().ShouldBe(1);

    [Fact]
    public void ARightStopEndsTheWordAtItAndACentredOneIsItsMiddle()
    {
        PlacedText text = SyntheticSlide.LayOut(SyntheticSlide.Shape(
            SyntheticSlide.Transform(20, 20, 600, 30),
            text: SyntheticSlide.Body(
                $"<a:p><a:pPr><a:tabLst>{Stop(200, "r")}{Stop(300, "ctr")}</a:tabLst></a:pPr>"
                + "<a:r><a:rPr lang=\"en-US\" sz=\"1200\"/><a:t>x\tright\tcentre</a:t></a:r></a:p>"))).Shapes[0].Text!;

        double start = text.Runs[1].Run.Origin.X.Points - 20;
        start.ShouldBeLessThan(190);
        (start + Width(text.Runs[1])).ShouldBe(200, 0.3);

        double centred = text.Runs[2].Run.Origin.X.Points - 20;
        (centred + (Width(text.Runs[2]) / 2)).ShouldBe(300, 0.3);

        static double Width(PlacedGlyphRun run) => run.Run.Glyphs.Sum(glyph => glyph.Advance.Points);
    }

    /// <summary>
    /// The binary format's ruler, from a deck LibreOffice wrote: four paragraphs, the third of them
    /// bulleted and the last with a right and a centred stop.
    /// </summary>
    [Fact]
    public void ABinaryRulersStopsAreReadAndMeasuredTheSameWay()
    {
        double[] starts = Starts(FeatureDeck.Slide("ppt-lines-and-tabs.ppt", 1));

        starts[..10].ShouldBe([0, 100, 250, 36, 136, 286, 0, 36, 100, 250], 0.3);
        starts[10].ShouldBe(0, 0.3);
        starts[11].ShouldBeInRange(165, 185);
        starts[12].ShouldBeInRange(275, 295);
    }

    /// <summary>The ruler's stops, and what a count longer than the record leaves of it.</summary>
    [Fact]
    public void ATabListLongerThanItsRulerIsNoList()
    {
        byte[] stops = [0x20, 3, 0, 0, 0xD0, 7, 2, 0];

        PptTextRuler read = Ruler([5, 0, 0, 0, 0x40, 2, 2, 0, .. stops]).ShouldNotBeNull();
        read.DefaultTab.ShouldBe((ushort)576);
        read.TabStops.ShouldBe([new PptTabStop(800, 0), new PptTabStop(2000, 2)]);

        PptTextRuler cut = Ruler([5, 0, 0, 0, 0x40, 2, 0xFF, 0xFF, .. stops]).ShouldNotBeNull();
        cut.DefaultTab.ShouldBe((ushort)576);
        (cut.TabStops ?? []).ShouldBeEmpty();
    }

    private static PptTextRuler? Ruler(byte[] payload)
    {
        DffRecordBuffer buffer = new(
            [0, 0, 0xA6, 0x0F, .. BitConverter.GetBytes((uint)payload.Length), .. payload]);
        return PptTextReader.RulerIn(buffer, 0, buffer.Length);
    }

    [Fact]
    public void AnOpenDocumentParagraphStylesStopsAreRead()
    {
        double[] starts = Starts(FeatureDeck.Slide("odp-tab-stops.fodp", 0));

        starts.ShouldBe([0, 100, 250, 36, 136, 286], 0.3);
    }
}
