using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A negative top margin puts the body that far from the edge whatever the header holds: it is not an offset
/// above the paper, and the header does not push the body down (words-15, AW-104D-RVSM).
/// </summary>
public sealed class NegativeMarginTests
{
    private const string Header = "<w:p><w:r><w:t>HEAD</w:t></w:r></w:p><w:p><w:r><w:t>HEAD</w:t></w:r></w:p>";

    /// <summary>Read off 26.8.4.1; the second row's body starts 1 mm under the header's top.</summary>
    [Theory]
    [InlineData(-1440, 720, false, 72)]
    [InlineData(-164, 1531, true, 79.4)]
    [InlineData(-1440, 1000, true, 72)]
    [InlineData(1440, 1000, true, 76.9)]
    public void TheBodyStartsAtItsMagnitude(int top, int header, bool heads, double expected)
    {
        double baseline = ParagraphFrameTests.Draw(
                MiniDocx.Build(
                    "<w:p><w:r><w:t>BODY</w:t></w:r></w:p>",
                    sectionProperties: "<w:pgSz w:w=\"12240\" w:h=\"15840\"/>"
                        + $"<w:pgMar w:top=\"{top}\" w:right=\"1440\" w:bottom=\"1440\" w:left=\"1440\" "
                        + $"w:header=\"{header}\" w:footer=\"720\" w:gutter=\"0\"/>",
                    header: heads ? Header : null).ToArray(),
                "margins.docx")
            .Single(word => word.Text == "BODY").Baseline;

        double top0 = ParagraphFrameTests.Draw(
                MiniDocx.Build("<w:p><w:r><w:t>BODY</w:t></w:r></w:p>").ToArray(), "margins.docx")
            .Single().Baseline - 72;

        (baseline - top0).ShouldBe(expected, 0.15);
    }
}
