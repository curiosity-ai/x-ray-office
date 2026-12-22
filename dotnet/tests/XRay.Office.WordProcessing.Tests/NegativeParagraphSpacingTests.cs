using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A negative <c>w:before</c> or <c>w:after</c> is no value at all, so the style's stands (39cecbad741).
/// </summary>
public sealed class NegativeParagraphSpacingTests
{
    private const string Styles =
        """
        <w:style w:type="paragraph" w:styleId="Spaced"><w:name w:val="Spaced"/>
        <w:pPr><w:spacing w:before="400" w:after="400"/></w:pPr></w:style>
        """;

    [Theory]
    [InlineData("""<w:pStyle w:val="Spaced"/>""", 20)]
    [InlineData("", 0)]
    public void ANegativeValueIsPassedOver(string style, int expected)
    {
        WordProcessingPages pages = MiniDocx.Layout(
            $"""
             <w:p><w:r><w:t>z</w:t></w:r></w:p><w:p><w:r><w:t>a</w:t></w:r></w:p>
             <w:p><w:pPr>{style}<w:spacing w:before="-200" w:after="-200"/></w:pPr><w:r><w:t>b</w:t></w:r></w:p>
             <w:p><w:r><w:t>c</w:t></w:r></w:p>
             """,
            Styles);

        IReadOnlyList<PlacedLine> lines = pages.Pages[0].Lines;
        double line = (lines[1].Top - lines[0].Top).Points;

        (lines[2].Top - lines[1].Top).Points.ShouldBe(line + expected, 0.1);
        (lines[3].Top - lines[2].Top).Points.ShouldBe(line + expected, 0.1);
    }
}
