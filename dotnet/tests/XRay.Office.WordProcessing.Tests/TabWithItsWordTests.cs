using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>A tab goes to the next line with the word behind it that did not fit (words-18).</summary>
/// <remarks>
/// <c>SwTextPortion::Format_</c>'s case C1. The line ended after the tab instead, so the word started at
/// the left edge and everything on the line after it stood too far left.
/// </remarks>
public sealed class TabWithItsWordTests
{
    /// <summary>The tab opens the line, and the word stands on its first stop.</summary>
    [Fact]
    public void TheTabOpensTheNextLine() => Left("<w:tab/>").ShouldBe(72 + 36, 0.5);

    /// <summary>With a blank behind the tab the tab stays, and the word is at the edge.</summary>
    [Fact]
    public void ABlankBehindItKeepsTheTab()
        => Left("""<w:tab/><w:t xml:space="preserve"> </w:t>""").ShouldBe(72, 0.5);

    // 451 pt of line, of which the text before the tab takes 400 or so and the word behind it 120.
    private static double Left(string between)
        => ParagraphFrameTests.Draw(
                MiniDocx.Build(
                    $"<w:p><w:r><w:t>{new string('n', 66)}</w:t>{between}<w:t>Incomprehensibilities</w:t></w:r></w:p>")
                    .ToArray(),
                "tab.docx")
            .Single(word => word.Text == "Incomprehensibilities").Left;
}
