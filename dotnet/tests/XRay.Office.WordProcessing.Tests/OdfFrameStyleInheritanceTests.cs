using System.Text;
using XRay.Office.Core.Documents;
using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A frame style that takes its parent's border or fill away draws neither (<c>odt/imageWithCaption.odt</c>).
/// </summary>
public sealed class OdfFrameStyleInheritanceTests
{
    [Theory]
    [InlineData("", true)]
    [InlineData("""fo:border="none" draw:fill="none" """, false)]
    [InlineData("""fo:border="none" fo:background-color="transparent" """, false)]
    public void AnExplicitNoneHidesTheParents(string stated, bool drawn)
    {
        string document = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0"
                xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0"
                xmlns:draw="urn:oasis:names:tc:opendocument:xmlns:drawing:1.0"
                xmlns:svg="urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0"
                xmlns:fo="urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0"
                office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.text"><office:styles>
            <style:style style:name="Frame" style:family="graphic"><style:graphic-properties
                fo:border="1pt solid #ff0000" fo:background-color="#00ff00"/></style:style></office:styles>
            <office:automatic-styles><style:style style:name="fr1" style:family="graphic"
                style:parent-style-name="Frame"><style:graphic-properties {stated}/></style:style></office:automatic-styles>
            <office:body><office:text><text:p><draw:frame draw:style-name="fr1" text:anchor-type="paragraph"
                svg:width="100pt" svg:height="50pt"><draw:text-box><text:p>In it</text:p></draw:text-box></draw:frame>By it</text:p>
            </office:text></office:body></office:document>
            """;

        using DocumentSource source = DocumentSource.FromStream(
            new MemoryStream(Encoding.UTF8.GetBytes(document)), "frame.fodt");
        using IDocument read = new WordProcessingReader().Read(source);
        PageFrame frame = ((WordProcessingPages)((IPaginatedDocument)read).Layout())
            .Blocks.OfType<PageParagraph>().Single().Frames.ShouldHaveSingleItem();

        (frame.BorderColour is not null).ShouldBe(drawn);
        (frame.Fill is not null).ShouldBe(drawn);
    }
}
