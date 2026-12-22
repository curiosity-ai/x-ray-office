using XRay.Office.Core.Documents;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.Presentations.Layout;
using XRay.Office.Text.Layout;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// A fitted paragraph centres its bullet in a box of the size the bullet is drawn at.
/// </summary>
/// <remarks>
/// <para>
/// <c>Outliner::ImpCalcBulletArea</c> takes the box from <c>ImplGetBulletSize</c>, whose cache is
/// keyed on the scaling (<c>Paragraph::IsBulletInvalid</c>), so each row of the autofit search
/// measures the bullet again. Releases before that key, 26.2 among them, kept the unscaled box and
/// drew the bullet below its text.
/// </para>
/// <para>
/// Measured on 26.8.4.1 with <c>probes/slides-r100/make-bullet-fit-probe.py</c>, one 24 pt bulleted
/// body per slide in a box swept 60…420 pt. Its first slide is the body below: the fit draws the text
/// at 10 pt with a baseline of 87.676 and the bullet at 85.833, 1.84 pt above it.
/// </para>
/// </remarks>
public class SlideFittedBulletBoxTests
{
    private const string Face = "Liberation Sans";

    private static (double Bullet, double Body) Baselines(double boxHeightPoints)
    {
        SlideTextBody body = new()
        {
            Insets = new Margins(Length.Zero, Length.Zero, Length.Zero, Length.Zero),
            Wraps = true,
            AutoFit = true,
            Anchor = TextAnchor.Top,
            FontIndependentLineSpacing = true,
            Paragraphs =
            [
                .. Enumerable.Range(0, 6).Select(i => new SlideParagraph(
                    $"Hxy {i}",
                    [new SlideTextRun(0, 5, Face, Length.FromPoints(24), 400, false, Colour.Black)],
                    TextAlignment.Start)
                {
                    Marker = new SlideMarker("\u2022", "OpenSymbol", 1.0, null, IsSymbol: true),
                    StartIndent = Length.FromPoints(36),
                    FirstLineIndent = -Length.FromPoints(36),
                }),
            ],
        };

        List<PlacedGlyphRun> placed = SlideTextLayout.Place(
            body,
            new DocRect(Length.Zero, Length.Zero, Length.FromPoints(400),
                        Length.FromPoints(boxHeightPoints)),
            new SlideFonts());

        PlacedGlyphRun bullet = placed.First(r => r.Run.Font.FamilyName.Contains("OpenSymbol"));
        PlacedGlyphRun text = placed.First(r => !r.Run.Font.FamilyName.Contains("OpenSymbol"));

        return (bullet.Run.Origin.Y.Points, text.Run.Origin.Y.Points);
    }

    /// <summary>The box is far too small, so the fit scales the text and the bullet with it.</summary>
    [Fact]
    public void AFittedBulletIsCentredInItsOwnScaledBox()
    {
        (double bullet, double text) = Baselines(60);

        (bullet - text).ShouldBe(-1.84, 0.06);
    }

    /// <summary>The control: a box big enough that nothing is scaled, where the rule reduces to
    /// centring the bullet against the line's text.</summary>
    [Fact]
    public void AnUnfittedBulletIsCentredAgainstTheLine()
    {
        (double bullet, double text) = Baselines(420);

        (bullet - text).ShouldBe(-3.88, 0.06);
    }
}
