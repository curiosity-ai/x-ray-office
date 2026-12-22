using XRay.Office.Core.Documents;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.Presentations.Layout;
using XRay.Office.Text.Layout;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// A fitted paragraph's first line clears the bullet at the size it is drawn at.
/// </summary>
/// <remarks>
/// <para>
/// The width half of the rule <see cref="SlideFittedBulletBoxTests"/> establishes for the height.
/// EditEngine starts the first line at <c>max(textLeft + firstLineOffset, bulletX)</c>, and
/// <c>bulletX</c> is the right edge of the bullet as measured under the current scaling.
/// </para>
/// <para>
/// Measured on 26.8.4.1 with six en-dash bullets at 56 pt fitted to 14: with <c>marL="742950"
/// indent="-285750"</c> every first line starts at the margin, 22.5 pt past the bullet; with
/// <c>indent="-50800"</c>, 4 pt, it starts 7.79 pt past the bullet, which is the en dash at 14 pt.
/// Releases before 26.8 measured the bullet unscaled and pushed the first line out to 31.13.
/// </para>
/// </remarks>
public class SlideFittedBulletReachTests
{
    private const string Face = "Liberation Sans";

    /// <summary>The level's margin, as <c>marL="742950"</c> states it.</summary>
    private const double MarginPoints = 58.5;

    /// <summary>Its hanging indent, as <c>indent="-285750"</c> states it.</summary>
    private const double HangingPoints = 22.5;

    /// <summary>Liberation Sans' en dash, <c>1139/2048</c> of an em.</summary>
    private const double DashEm = 1139.0 / 2048.0;

    /// <summary>
    /// The x of every line the body drew, and the scale the fit chose, in one pass.
    /// </summary>
    /// <remarks>
    /// The marker names its own typeface, so its width is Liberation Sans' rather than a
    /// substitute's — which is what makes <see cref="DashEm"/> a stated metric rather than a
    /// measurement of whatever the machine happened to resolve.
    /// </remarks>
    /// <param name="boxHeightPoints">The box's height, which is what decides the fit.</param>
    /// <param name="symbol">Whether the marker is a fixed character rather than a number.</param>
    /// <param name="hangingPoints">How far left of the margin the marker is drawn.</param>
    private static (List<double> Lefts, double Size) Lines(
        double boxHeightPoints, bool symbol = true, double hangingPoints = HangingPoints)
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
                .. Enumerable.Range(0, 4).Select(_ => new SlideParagraph(
                    "One two three four five six seven eight nine ten eleven twelve thirteen",
                    [
                        new SlideTextRun(
                            0, 70, Face, Length.FromPoints(56), 400, false, Colour.Black),
                    ],
                    TextAlignment.Start)
                {
                    Marker = new SlideMarker("–", Face, 1.0, null, IsSymbol: symbol),
                    StartIndent = Length.FromPoints(MarginPoints),
                    FirstLineIndent = -Length.FromPoints(hangingPoints),
                }),
            ],
        };

        List<PlacedGlyphRun> placed = SlideTextLayout.Place(
            body,
            new DocRect(Length.Zero, Length.Zero, Length.FromPoints(300),
                        Length.FromPoints(boxHeightPoints)),
            new SlideFonts());

        // The bullet is one glyph of the same face at the same place on every paragraph; the lines
        // are everything else, in the order they were drawn.
        List<double> lefts = [.. placed.Where(run => run.Run.Glyphs.Count > 1)
                                       .Select(run => run.Run.Origin.X.Points)];

        double size = placed.Count == 0 ? 0.0 : placed[0].Run.FontSize.Points;
        return (lefts, size);
    }

    /// <summary>
    /// A hanging indent wide enough for the drawn marker keeps the first line at the margin, whether
    /// the marker is a character or a number.
    /// </summary>
    [Theory]
    [InlineData(120, true)]
    [InlineData(200, true)]
    [InlineData(120, false)]
    public void AFittedParagraphsFirstLineStaysAtTheMargin(double boxHeightPoints, bool symbol)
    {
        (List<double> lefts, _) = Lines(boxHeightPoints, symbol);

        lefts.Count.ShouldBeGreaterThan(4);
        lefts.ShouldAllBe(left => Math.Abs(left - MarginPoints) < 0.1);
    }

    /// <summary>
    /// A hanging indent narrower than the drawn marker is overridden by the marker's own advance.
    /// </summary>
    [Theory]
    [InlineData(120)]
    [InlineData(200)]
    [InlineData(400)]
    public void AFittedParagraphsFirstLineClearsItsDrawnBullet(double boxHeightPoints)
    {
        const double hanging = 4;
        (List<double> lefts, double size) = Lines(boxHeightPoints, hangingPoints: hanging);

        double first = MarginPoints - hanging + (DashEm * size);

        lefts.ShouldAllBe(left => Math.Abs(left - first) < 0.1 || Math.Abs(left - MarginPoints) < 0.1);
        lefts.Count(left => Math.Abs(left - first) < 0.1).ShouldBeGreaterThan(0);
    }

    /// <summary>
    /// The three boxes fit to more than one size, so the reach above follows the size and is not one
    /// constant.
    /// </summary>
    [Fact]
    public void TheBoxesFitToMoreThanOneSize()
    {
        double[] sizes = [Lines(120).Size, Lines(200).Size, Lines(400).Size];

        sizes.Distinct().Count().ShouldBeGreaterThan(1);
        sizes.ShouldAllBe(size => size > 0.0 && size < 56.0);
    }
}
