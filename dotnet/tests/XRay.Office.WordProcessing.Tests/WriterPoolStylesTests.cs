using System.Text;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A paragraph naming one of Writer's own styles in an ODT that does not define it looks as Writer's
/// pool has it.
/// </summary>
/// <remarks>
/// Converters write <c>text:style-name="Title"</c> and no such style. The title was body text here and
/// 28 pt, bold and centred in LibreOffice (misc-04). The values are <c>DocumentStylePoolManager.cxx</c>'s.
/// </remarks>
public sealed class WriterPoolStylesTests
{
    [Theory]
    [InlineData("Title", 28)]
    [InlineData("Subtitle", 18)]
    [InlineData("Heading_20_1", 18)]
    [InlineData("Heading_20_2", 16)]
    [InlineData("Heading", 14)]
    [InlineData("Standard", 12)]
    public void AnUndefinedStyleIsThePools(string style, double size)
        => Draw(style).Size.ShouldBe(size, 0.05);

    [Fact]
    public void ATitleIsCentred()
    {
        DrawnWord title = Draw("Title");
        ((title.Left + title.Right) / 2).ShouldBe(595.3 / 2, 1);
        title.Family.ShouldContain("Sans");
    }

    /// <summary>What the document defines is its own business.</summary>
    [Fact]
    public void ADefinedStyleIsTheDocuments()
        => Draw("Title", """
            <style:style style:name="Title" style:family="paragraph"><style:text-properties fo:font-size="20pt"/></style:style>
            """).Size.ShouldBe(20, 0.05);

    private static DrawnWord Draw(string style, string defined = "")
        => ParagraphFrameTests.Draw(Encoding.UTF8.GetBytes(
            $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0"
                xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0"
                xmlns:fo="urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0"
                office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.text">
              <office:styles><style:default-style style:family="paragraph">
                  <style:text-properties fo:font-family="'Liberation Serif'" fo:font-size="12pt"/></style:default-style>
                <style:style style:name="Standard" style:family="paragraph"/>{defined}</office:styles>
              <office:automatic-styles><style:page-layout style:name="pm1"><style:page-layout-properties
                fo:page-width="21.001cm" fo:page-height="29.7cm" fo:margin-top="2cm" fo:margin-bottom="2cm"
                fo:margin-left="2cm" fo:margin-right="2cm"/></style:page-layout></office:automatic-styles>
              <office:master-styles><style:master-page style:name="Standard" style:page-layout-name="pm1"/></office:master-styles>
              <office:body><office:text><text:p text:style-name="{style}">Word</text:p></office:text></office:body>
            </office:document>
            """), "pool.fodt").ShouldHaveSingleItem();
}
