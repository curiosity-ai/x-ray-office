using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>Paragraph frames as a DOC states them.</summary>
public sealed class DocParagraphFrameTests
{
    /// <summary>
    /// A frame with no width is as wide as its text, so that one centred on the page is in its middle.
    /// </summary>
    /// <remarks>
    /// It is how Word writes a page number in a running foot, and as wide as the column it was drawn at
    /// the left margin (words-12). <c>StopApo</c>, <c>ww8par6.cxx</c>:2784-2807.
    /// </remarks>
    [Theory]
    [InlineData(-4, 306)]
    [InlineData(0, 72 + 12)]
    public void AFrameWithoutAWidthIsAsWideAsItsText(int across, double middle)
    {
        byte[] section =
        [
            .. MiniDoc.Sprm16(0xB01F, 12240), .. MiniDoc.Sprm16(0xB020, 15840),
            .. MiniDoc.Sprm16(0xB021, 1440), .. MiniDoc.Sprm16(0xB022, 1440),
        ];

        // Positioned against the margin across and the page down, 200 pt from its top.
        byte[] frame =
        [
            .. MiniDoc.Sprm(0x261B, 0x50), .. MiniDoc.Sprm16(0x8418, across), .. MiniDoc.Sprm16(0x8419, 4000),
        ];

        MiniDoc document = new() { Section = section };
        document.Paragraph("1234", frame).Paragraph("Body");

        DrawnWord number = ParagraphFrameTests.Draw(document.Build().ToArray(), "frame.doc")
            .Single(word => word.Text == "1234");
        ((number.Left + number.Right) / 2).ShouldBe(middle, 3);
    }
}
