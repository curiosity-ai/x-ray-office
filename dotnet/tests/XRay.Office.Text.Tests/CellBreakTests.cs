using XRay.Office.Core.Units;
using XRay.Office.Text.Fonts;
using XRay.Office.Text.Layout;
using Shouldly;

namespace XRay.Office.Text.Tests;

/// <summary>
/// A stretch that breaks between characters rather than between words.
/// </summary>
/// <remarks>
/// <para>
/// EditEngine's field. A field is one portion of the line: when it does not fit in the room left it
/// moves whole to the next line, and only a field wider than a whole line is broken, filled to the
/// cell with <c>XBreakIterator::nextCharacters(…, SKIPCELL, …)</c>
/// (<c>ImpEditEngine::CreateLines</c>' <c>EE_FEATURE_FIELD</c> branch). A cell is a grapheme cluster,
/// so on Latin text that is a break at any character. What follows such a field starts a new line.
/// </para>
/// <para>
/// This is the behaviour of 26.8.4 (ea13a92b008, tdf#159861). Releases 24.8 to 26.8.3 filled the field
/// into the room left on the line it followed text on. Neither the word breaker nor the solidus glue —
/// see <see cref="SolidusGlueTests"/> — is asked about a break inside one.
/// </para>
/// </remarks>
public class CellBreakTests
{
    private static readonly Length Size = Length.FromPoints(10);

    /// <summary>The URL a slide's hyperlink is, without the blanks a word breaker needs.</summary>
    private const string Url = "https://example.org/one-two/three-four/five";

    /// <summary>
    /// Without the stretch the line breaks at a separator; with it, at the fitting limit.
    /// </summary>
    [Fact]
    public void ACellBrokenStretchBreaksWhereTheWidthRunsOutRatherThanAtASeparator()
    {
        // A width that ends part way through `two`, so the last separator that fits is the
        // hyphen four characters earlier.
        (LineFiller filler, MeasuredParagraph measured, Length width) = Fill(Url, Url[..26]);

        int plain = filler.Fill(measured, width)[0].End;
        int cell = filler.Fill(measured, width, cellBroken: [new CellBrokenSpan(0, Url.Length)])[0].End;

        // The assertion is what the two breaks *are*, not where: UAX #14 can only end a line
        // after one of this string's separators, and the cell rule ends it wherever the width
        // ran out — which is what a URL breaking mid-token looks like.
        Url[plain - 1].ShouldBeOneOf('/', '-');
        Url[cell - 1].ShouldNotBeOneOf('/', '-');
        cell.ShouldBeGreaterThan(plain);
    }

    /// <summary>
    /// A field behind text moves whole to the next line, and is broken there only if it is wider than
    /// that line. What follows it takes a line of its own.
    /// </summary>
    [Fact]
    public void AWideStretchStartsAndEndsItsOwnLines()
    {
        const string text = "See " + Url + " tail";
        CellBrokenSpan[] field = [new CellBrokenSpan(4, Url.Length)];
        (LineFiller filler, MeasuredParagraph measured, Length width) = Fill(text, Url[..26]);

        int[] starts = [.. filler.Fill(measured, width, cellBroken: field).Select(line => line.Start)];

        starts.Length.ShouldBe(4);
        starts[0].ShouldBe(0);
        starts[1].ShouldBe(4);
        Url[starts[2] - 4 - 1].ShouldNotBeOneOf('/', '-');
        starts[3].ShouldBe(4 + Url.Length);
    }

    /// <summary>A field that does not fit behind text but fits a line of its own is not broken.</summary>
    [Fact]
    public void AStretchThatFitsALineOfItsOwnMovesDownWhole()
    {
        const string text = "See https://a.example/bb/ tail";
        CellBrokenSpan[] field = [new CellBrokenSpan(4, 21)];
        (LineFiller filler, MeasuredParagraph measured, Length width) = Fill(text, text[..24]);

        IReadOnlyList<TextLine> lines = [.. filler.Fill(measured, width, cellBroken: field)];

        lines[0].End.ShouldBe(4);
        lines[1].Start.ShouldBe(4);
        lines[1].End.ShouldBeGreaterThanOrEqualTo(25);
    }

    /// <summary>A stretch that fits its line is not broken at all.</summary>
    /// <remarks>
    /// The control for the whole feature. A field's rule only ever fires when the field overflows,
    /// so a document whose links are short must lay out identically with and without it.
    /// </remarks>
    [Fact]
    public void AStretchThatFitsIsNotBroken()
    {
        (LineFiller filler, MeasuredParagraph measured, Length width) = Fill(Url, Url);

        filler.Fill(measured, width, cellBroken: [new CellBrokenSpan(0, Url.Length)])
            .Count.ShouldBe(1);
    }

    /// <summary>A break at the stretch's own start or end is not a break <em>inside</em> it.</summary>
    /// <remarks>
    /// Strictly inside, which is what the two consumers of this predicate want: a line beginning at
    /// the stretch's start is the line the field <em>starts</em> on and not one it spilled onto, so
    /// it takes an ordinary line height, and the solidus glue at an edge belongs to the text around
    /// the stretch. It is <em>not</em> a statement about which opportunities exist — see
    /// <see cref="TheStretchesOwnStartIsAnOpportunity"/>.
    /// </remarks>
    [Fact]
    public void TheStretchesOwnEdgesAreNotBreaksInsideIt()
    {
        new CellBrokenSpan(4, 6).BreaksInside(4).ShouldBeFalse();
        new CellBrokenSpan(4, 6).BreaksInside(5).ShouldBeTrue();
        new CellBrokenSpan(4, 6).BreaksInside(10).ShouldBeFalse();
    }

    /// <summary>
    /// The stretch's own start is an opportunity, so a field moves down whole even where the language
    /// offers no break in front of it.
    /// </summary>
    /// <remarks>
    /// The text is the shape a corpus deck writes: a link inside brackets, where the opening bracket is
    /// <c>OP</c> and prohibits a break after itself. The reference leaves the <c>(</c> at the end of the
    /// line and puts the whole link on the next one (<c>probes/pptx-field-r82/</c>'s <c>g23</c>).
    /// </remarks>
    [Fact]
    public void TheStretchesOwnStartIsAnOpportunity()
    {
        const string text = "aaa bbb (https://example.org/x";
        int link = text.IndexOf("https", StringComparison.Ordinal);

        (LineFiller filler, MeasuredParagraph measured, Length width) = Fill(text, text[..link]);

        // Room for everything up to and including the bracket, and not for the link's first
        // character. Without the stretch the only opportunity there is in front of the bracket.
        filler.Fill(measured, width)[0].End.ShouldBe(8);
        filler.Fill(measured, width, cellBroken: [new CellBrokenSpan(link, text.Length - link)])[0]
            .End.ShouldBe(link);
    }

    /// <summary>
    /// A filler over Carlito, the paragraph measured across one run, and the width of a prefix.
    /// </summary>
    private static (LineFiller Filler, MeasuredParagraph Measured, Length Width) Fill(
        string text, string upTo)
    {
        string? path = FindFont("Carlito-Regular.ttf");
        Assert.SkipWhen(path is null, "Carlito is not installed; see check-env.sh");

        OpenTypeFace face = OpenTypeFace.ReadFile(path!).ShouldNotBeNull();
        TextMeasurer measurer = new(face);

        return (
            new LineFiller(measurer),
            MeasuredParagraph.Measure(text, [new FormattedRun(0, text.Length, face, Size)]),
            measurer.Measure(upTo, Size));
    }

    private static string? FindFont(string fileName)
    {
        foreach (string directory in new[]
                 {
                     "/usr/share/fonts/truetype/crosextra",
                     "/usr/share/fonts/truetype",
                     "/usr/share/fonts",
                 })
        {
            if (!Directory.Exists(directory)) continue;

            string? found = Directory
                .EnumerateFiles(directory, fileName, SearchOption.AllDirectories)
                .FirstOrDefault();
            if (found is not null) return found;
        }

        return null;
    }
}
