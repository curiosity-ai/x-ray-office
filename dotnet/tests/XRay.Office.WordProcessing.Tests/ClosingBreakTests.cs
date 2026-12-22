using XRay.Office.Core.Documents;
using XRay.Office.TestKit;
using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// The empty line behind a break that ends a paragraph is as tall as the paragraph's mark, not as the text
/// in front of it (words-15).
/// </summary>
/// <remarks>
/// Templates end a heading at 26 pt with a break and a mark at 8 pt to leave a small gap. Measured at the first
/// run's size, everything under the heading stood a line of that size too low.
/// </remarks>
public sealed class ClosingBreakTests
{
    /// <summary>
    /// Read off 26.8.4.1 with no spacing: a 36 pt line is 41.4 pt high, a 4 pt one 4.6 and a 20 pt one 23.
    /// </summary>
    [Theory]
    [InlineData(8, 72, 4.6)]
    [InlineData(40, 20, 23)]
    public void TheMarkSizesIt(int mark, int text, double height)
    {
        double without = After($"""<w:r><w:rPr>{Font(text)}</w:rPr><w:t>Title</w:t></w:r>""", mark);
        double with = After(
            $"""<w:r><w:rPr>{Font(text)}</w:rPr><w:t>Title</w:t></w:r><w:r><w:rPr>{Font(text)}</w:rPr><w:br/></w:r>""", mark);

        (with - without).ShouldBe(height, 0.1);
    }

    /// <summary>
    /// A DOC's mark counts whether it shares its formatting with the text, has its own or states none
    /// (<c>info-bulletin-601.doc</c>, <c>1245685 1 Comment.doc</c>).
    /// </summary>
    [Theory]
    [InlineData(null, 36)]
    [InlineData(16, 8)]
    [InlineData(0, 10)]
    public void ADocsMarkSizesItToo(int? mark, double size)
    {
        PageParagraph paragraph = new MiniDoc()
            .Paragraph("Title\v", chpx: MiniDoc.Sprm16(0x4A43, 72),
                mark: mark switch { null => null, 0 => [], int stated => MiniDoc.Sprm16(0x4A43, (ushort)stated) })
            .Paragraph("After")
            .Layout().Blocks.OfType<PageParagraph>().First();

        paragraph.EndOfText.ShouldNotBeNull().EmSize.Points.ShouldBe(size);
    }

    /// <summary>
    /// A paragraph of anchored shapes alone is as tall as its mark too, not as the anchors' own run
    /// (<c>644730BRI0mna000BOX361539B00public0.doc</c>: 20 pt over 11). An empty shape field stands for them.
    /// </summary>
    [Fact]
    public void ADocParagraphOfAnchorsIsAsTallAsItsMark()
    {
        PageParagraph paragraph = new MiniDoc()
            .Paragraph("\u0013 SHAPE \u0014\u0015", chpx: MiniDoc.Sprm16(0x4A43, 40), mark: MiniDoc.Sprm16(0x4A43, 22))
            .Paragraph("After")
            .Layout().Blocks.OfType<PageParagraph>().First();

        paragraph.Text.ShouldBeEmpty();
        paragraph.EmSize.Points.ShouldBe(11);
    }

    /// <summary>And an ODF paragraph names its mark's style.</summary>
    [Fact]
    public void AnOdfParagraphNamesItsMarksStyle()
    {
        const string document = """
            <?xml version="1.0" encoding="UTF-8"?>
            <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0"
                xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0"
                xmlns:fo="urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0"
                xmlns:loext="urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0"
                office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.text"><office:automatic-styles>
            <style:style style:name="T1" style:family="text"><style:text-properties fo:font-size="2pt"/></style:style>
            </office:automatic-styles><office:body><office:text>
            <text:p loext:marker-style-name="T1">Title<text:line-break/></text:p><text:p>After</text:p>
            </office:text></office:body></office:document>
            """;

        using DocumentSource source = DocumentSource.FromStream(
            new MemoryStream(System.Text.Encoding.UTF8.GetBytes(document)), "mark.fodt");
        using IDocument read = new WordProcessingReader().Read(source);
        PageParagraph[] paragraphs =
            [.. ((WordProcessingPages)((IPaginatedDocument)read).Layout()).Blocks.OfType<PageParagraph>()];

        paragraphs[0].EndOfText.ShouldNotBeNull().EmSize.Points.ShouldBe(2);
        paragraphs[1].EndOfText.ShouldBeNull();
    }

    private static double After(string runs, int mark)
        => ParagraphFrameTests.Draw(
                MiniDocx.Build(
                    $"<w:p><w:pPr><w:rPr>{Font(mark)}</w:rPr></w:pPr>{runs}</w:p>"
                    + $"<w:p><w:r><w:rPr>{Font(20)}</w:rPr><w:t>After</w:t></w:r></w:p>").ToArray(),
                "break.docx")
            .Single(word => word.Text == "After").Baseline;

    private static string Font(int halfPoints)
        => $"""<w:rFonts w:ascii="Liberation Serif" w:hAnsi="Liberation Serif"/><w:sz w:val="{halfPoints}"/>""";
}
