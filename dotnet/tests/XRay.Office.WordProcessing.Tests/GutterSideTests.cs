using System.Text;
using XRay.Office.Core.Documents;
using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A gutter is on the left of the page unless the section says it is on the right.
/// </summary>
/// <remarks>
/// A variation notice states a 1417 twip gutter with <c>w:rtlGutter</c>, and all of its text was 70 pt
/// too far right (words-17).
/// </remarks>
public sealed class GutterSideTests
{
    [Theory]
    [InlineData("", 108)]
    [InlineData("<w:rtlGutter/>", 72)]
    [InlineData("""<w:rtlGutter w:val="0"/>""", 108)]
    public void InADocx(string side, double left)
        => Check(MiniDocx.Layout(
            "<w:p><w:r><w:t>Text</w:t></w:r></w:p>",
            sectionProperties: $"""
                <w:pgSz w:w="12240" w:h="15840"/>
                <w:pgMar w:top="1440" w:right="1440" w:bottom="1440" w:left="1440"
                         w:header="720" w:footer="720" w:gutter="720"/>{side}
                """), left);

    [Theory]
    [InlineData("", 108)]
    [InlineData(@"\rtlgutter", 72)]
    public void InAnRtf(string side, double left)
    {
        string rtf = $@"{{\rtf1\ansi\paperw12240\paperh15840\margl1440\margr1440\gutter720{side}\sectd{side} Text\par}}";

        using DocumentSource source = DocumentSource.FromStream(
            new MemoryStream(Encoding.ASCII.GetBytes(rtf)), "gutter.rtf");
        using IDocument document = new WordProcessingReader().Read(source);
        Check((WordProcessingPages)((IPaginatedDocument)document).Layout(), left);
    }

    [Theory]
    [InlineData(0, 108)]
    [InlineData(1, 72)]
    public void InADoc(int onRight, double left)
        => Check(new MiniDoc
        {
            Section =
            [
                .. MiniDoc.Sprm16(0xB01F, 12240), .. MiniDoc.Sprm16(0xB020, 15840),
                .. MiniDoc.Sprm16(0xB021, 1440), .. MiniDoc.Sprm16(0xB022, 1440),
                .. MiniDoc.Sprm16(0xB025, 720), .. MiniDoc.Sprm(0x322A, (byte)onRight),
            ],
        }.Paragraph("Text").Layout(), left);

    private static void Check(WordProcessingPages pages, double left)
    {
        pages.Pages[0].BodyArea.X.Points.ShouldBe(left, 0.05);
        pages.Pages[0].BodyArea.Width.Points.ShouldBe(612 - 144 - 36, 0.1);
    }
}
