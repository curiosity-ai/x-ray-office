using XRay.Office.Core.Documents;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.Presentations.Layout;
using XRay.Office.Text.Layout;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// Where a hyperlink wider than its line puts itself and what surrounds it.
/// </summary>
/// <remarks>
/// EditEngine moves such a field whole to a line of its own, fills it to the cell there, and starts
/// what follows on the next line (ea13a92b008, tdf#159861, in 26.8.4). Every figure is 26.8.4.1's,
/// read out of its PDF of the same text at 16 pt in a 14 x 5 cm box at (1 cm, 1 cm).
/// </remarks>
public class SlideWideFieldTests
{
    private const string Url =
        "https://www.example.org/hr-connect/organisational-development/"
        + "career-and-development-planning-framework/leadership/";

    private static readonly Length TwoCentimetres = Length.FromMm100(2000);

    /// <summary>The left edge and baseline of every line that draws something, in reading order.</summary>
    private static List<(double X, double Y)> Lines(
        string before,
        string after,
        Length startIndent = default,
        Length firstLineIndent = default,
        TextAnchor anchor = TextAnchor.Top,
        bool ignoresBreak = false)
    {
        string text = before + Url + after;
        List<SlideTextRun> runs = [];

        if (before.Length > 0) runs.Add(Run(0, before.Length));
        runs.Add(Run(before.Length, Url.Length) with { IsField = true });
        if (after.Length > 0) runs.Add(Run(before.Length + Url.Length, after.Length));

        SlideTextBody body = new()
        {
            Insets = new Margins(Length.Zero, Length.Zero, Length.Zero, Length.Zero),
            Wraps = true,
            Anchor = anchor,
            FontIndependentLineSpacing = true,
            IgnoresBreakAfterWideField = ignoresBreak,
            Paragraphs =
            [
                new SlideParagraph(text, runs, TextAlignment.Start)
                {
                    StartIndent = startIndent,
                    FirstLineIndent = firstLineIndent,
                },
            ],
        };

        DocRect box = new(
            Length.FromMm100(1000), Length.FromMm100(1000),
            Length.FromMm100(14000), Length.FromMm100(5000));

        return
        [
            .. SlideTextLayout.Place(body, box, new SlideFonts())
                .Where(run => run.Run.Glyphs.Count > 0)
                .GroupBy(run => Math.Round(run.Run.Origin.Y.Points, 1))
                .OrderBy(line => line.Key)
                .Select(line => (
                    line.Min(run => run.Run.Origin.X.Points),
                    line.First().Run.Origin.Y.Points)),
        ];

        static SlideTextRun Run(int start, int length)
            => new(start, length, "Liberation Sans", Length.FromPoints(16), 400, false, Colour.Black);
    }

    private static void ShouldBeAt(
        List<(double X, double Y)> lines, params (double X, double Y)[] expected)
    {
        lines.Count.ShouldBe(expected.Length);

        for (int i = 0; i < expected.Length; i++)
        {
            lines[i].X.ShouldBe(expected[i].X, 0.06, $"line {i + 1} across");
            lines[i].Y.ShouldBe(expected[i].Y, 0.06, $"line {i + 1} down");
        }
    }

    /// <summary>Text, the field's three lines, and text: five lines.</summary>
    [Fact]
    public void TheFieldTakesLinesOfItsOwn()
        => ShouldBeAt(
            Lines("Intro ", " tail"),
            (28.32, 44.306), (28.32, 63.496), (28.32, 79.483), (28.32, 95.471), (28.32, 114.661));

    /// <summary>A hanging indent: every line of the field starts at the paragraph's margin.</summary>
    [Fact]
    public void AFieldAfterTextStartsAtTheHangingMargin()
        => ShouldBeAt(
            Lines("Intro ", " tail", TwoCentimetres, -TwoCentimetres),
            (28.32, 44.306), (85.01, 63.496), (85.01, 79.483), (85.01, 95.471), (85.01, 114.661));

    /// <summary>
    /// A field that opens the paragraph keeps the first line's indent on every line it spills onto.
    /// </summary>
    [Fact]
    public void AFieldsSpillLinesStartWhereTheFieldStarted()
        => ShouldBeAt(
            Lines("", " and more", firstLineIndent: TwoCentimetres),
            (85.01, 44.306), (85.01, 60.293), (85.01, 76.280), (28.32, 95.471));

    /// <summary>
    /// The hard break after the field opens an empty line, which a PPTX import does not draw
    /// (tdf#148966) and other readers do.
    /// </summary>
    [Fact]
    public void ABreakAfterTheFieldIsAnEmptyLineOnlyOutsidePptx()
    {
        Lines("", "\u2028next", ignoresBreak: true)[^1].Y.ShouldBe(95.471, 0.06);
        Lines("", "\u2028next")[^1].Y.ShouldBe(114.661, 0.06);
    }

    /// <summary>The line that is not drawn is still counted in the height that anchors the box.</summary>
    [Fact]
    public void TheUndrawnLineStillCountsInTheBlocksHeight()
        => Lines("", "\u2028next", anchor: TextAnchor.Middle, ignoresBreak: true)[0].Y.ShouldBe(
            Lines("", "\u2028next", anchor: TextAnchor.Middle)[0].Y, 0.01);
}
