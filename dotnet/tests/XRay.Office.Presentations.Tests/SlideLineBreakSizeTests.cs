using XRay.Office.Presentations.Layout;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// A line break has a size of its own, which is the height of a line that holds nothing else.
/// </summary>
/// <remarks>
/// Each body is 20 pt text, then <c>c</c> in a second paragraph. The numbers are how far below the
/// first line LibreOffice 26.8.4.1 puts it, read off its PDF.
/// </remarks>
public class SlideLineBreakSizeTests
{
    private const string Font = "<a:latin typeface=\"Liberation Sans\"/>";

    private static string Run(string text)
        => $"<a:r><a:rPr lang=\"en-US\" sz=\"2000\">{Font}</a:rPr><a:t>{text}</a:t></a:r>";

    private static string Break(int size) => $"<a:br><a:rPr sz=\"{size}\">{Font}</a:rPr></a:br>";

    private static string End(int size) => $"<a:endParaRPr sz=\"{size}\"/>";

    public static TheoryData<string, string, double> Bodies => new()
    {
        { "two small breaks", Run("a") + Break(800) + Break(800) + Run("b"), 57.6 },
        { "two large breaks", Run("a") + Break(4000) + Break(4000) + Run("b"), 96 },

        // A break after text is no taller than the text says.
        { "one large break", Run("a") + Break(4000) + Run("b"), 48 },

        // The empty line after a last break is that break's too.
        { "small break last", Run("a") + Break(800), 33.6 },
        { "large break last", Run("a") + Break(4000), 72 },

        // What the paragraph's end states beats its last break and only that one.
        { "end properties", Run("a") + Break(800) + Break(800) + End(3000), 96 },
        { "end properties after text", Run("a") + Break(4000) + Run("b") + End(3000), 48 },
    };

    [Theory]
    [MemberData(nameof(Bodies))]
    public void ABlankLineIsAsTallAsTheBreakThatMadeIt(string body, string paragraph, double expected)
    {
        IReadOnlyList<PlacedGlyphRun> runs = SyntheticSlide.LayOut(SyntheticSlide.Shape(
                SyntheticSlide.Transform(20, 20, 60, 300),
                text: SyntheticSlide.Body($"<a:p>{paragraph}</a:p><a:p>{Run("c")}</a:p>")))
            .Shapes[0].Text!.Runs;

        (runs[^1].Run.Origin.Y - runs[0].Run.Origin.Y).Points.ShouldBe(expected, 0.1, body);
    }

    [Fact]
    public void SpacingInPercentIsOfTheLargestSizeABreakCounted()
    {
        const string Spaced = "<a:pPr><a:spcBef><a:spcPct val=\"100000\"/></a:spcBef></a:pPr>";
        IReadOnlyList<PlacedGlyphRun> runs = SyntheticSlide.LayOut(SyntheticSlide.Shape(
                SyntheticSlide.Transform(20, 20, 60, 300),
                text: SyntheticSlide.Body(
                    $"<a:p>{Run("z")}</a:p><a:p>{Spaced}{Run("a")}{Break(4000)}{Run("b")}</a:p>")))
            .Shapes[0].Text!.Runs;

        (runs[1].Run.Origin.Y - runs[0].Run.Origin.Y).Points.ShouldBe(64, 0.1);
    }
}
