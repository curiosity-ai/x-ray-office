using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.Presentations.Layout;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// The colour <c>a:highlight</c> puts behind a run. The numbers are LibreOffice 26.8.4.1's own, read
/// off its PDF of the same runs.
/// </summary>
public class SlideHighlightTests
{
    private const string Yellow = "<a:highlight><a:srgbClr val=\"FFFF00\"/></a:highlight>";

    private static string Run(string text, string attributes = "sz=\"2000\"", string highlight = Yellow)
        => $"<a:r><a:rPr lang=\"en-US\" {attributes}>{highlight}<a:latin typeface=\"Liberation Sans\"/></a:rPr><a:t>{text}</a:t></a:r>";

    private static IReadOnlyList<PlacedGlyphRun> Runs(string runs)
        => SyntheticSlide.LayOut(SyntheticSlide.Shape(
            SyntheticSlide.Transform(20, 20, 600, 60), text: SyntheticSlide.Body($"<a:p>{runs}</a:p>"))).Shapes[0].Text!.Runs;

    [Fact]
    public void TheBoxIsTheRunsOwnWidthAndItsFacesHeight()
    {
        IReadOnlyList<PlacedGlyphRun> runs = Runs(Run("plain ", highlight: "") + Run("high light gy") + Run(" plain", highlight: ""));

        runs.Select(run => run.Highlight is not null).ShouldBe([false, true, false]);
        TextHighlight box = runs[1].Highlight!.Value;

        box.Colour.ShouldBe(Colour.FromRgb(0xFFFF00));
        box.Box.X.ShouldBe(runs[1].Run.Origin.X);
        box.Box.Width.Points.ShouldBe(106.9, 0.2);
        box.Box.Height.Points.ShouldBe(22.34, 0.1);
        (box.Box.Y + box.Box.Height - runs[1].Run.Origin.Y).Points.ShouldBe(4.22, 0.1);
    }

    [Fact]
    public void BesideLargerTextTheBoxIsItsOwnRunsHeight()
    {
        IReadOnlyList<PlacedGlyphRun> runs = Runs(Run("big", "sz=\"4000\"") + Run("small"));

        runs[0].Highlight!.Value.Box.Height.Points.ShouldBe(44.7, 0.2);
        runs[1].Highlight!.Value.Box.Height.Points.ShouldBe(22.34, 0.1);
    }

    [Fact]
    public void ASuperscriptsBoxStandsOnTheLinesBaseline()
    {
        IReadOnlyList<PlacedGlyphRun> runs = Runs(Run("sup", "sz=\"2000\" baseline=\"30000\"") + Run("text"));

        runs[0].Run.Origin.Y.ShouldBeLessThan(runs[1].Run.Origin.Y);
        runs[0].Highlight!.Value.Box.Y.ShouldBe(runs[1].Highlight!.Value.Box.Y);
        runs[0].Highlight!.Value.Box.Height.ShouldBe(runs[1].Highlight!.Value.Box.Height);
    }

    [Fact]
    public void TheGapATabMakesIsLeftBare()
    {
        IReadOnlyList<PlacedGlyphRun> runs = Runs(Run("a\tb"));

        runs.Count.ShouldBe(2);
        (runs[0].Highlight!.Value.Box.X + runs[0].Highlight!.Value.Box.Width).Points
            .ShouldBeLessThan(runs[1].Highlight!.Value.Box.X.Points - 20);
    }

    [Fact]
    public void TheSlideFillsTheBox()
    {
        RecordingDrawingSink sink = new();
        sink.BeginPage(new DocSize(Length.FromPoints(720), Length.FromPoints(540)));
        SlideDrawing.Draw(
            SyntheticSlide.LayOut(SyntheticSlide.Shape(
                SyntheticSlide.Transform(20, 20, 600, 60), text: SyntheticSlide.Body($"<a:p>{Run("x")}</a:p>"))),
            sink);
        sink.EndPage();

        sink.Pages[0].FilledPaths.ShouldContain(
            fill => fill.Paint is SolidPaint && ((SolidPaint)fill.Paint).Colour == Colour.FromRgb(0xFFFF00));
    }
}
