using System.Text;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A text frame's words are clear of the objects anchored in the frame.
/// </summary>
/// <remarks>
/// It is how Writer writes a picture with a caption: a frame holding one paragraph, which anchors the
/// picture and holds the caption. The caption was drawn over the top of the picture and the frame ended
/// under its text (words-23).
/// </remarks>
public sealed class CaptionedFrameTests
{
    [Fact]
    public void TheCaptionIsUnderThePicture()
    {
        List<DrawnWord> words = ParagraphFrameTests.Draw(Encoding.UTF8.GetBytes(
            """
            <?xml version="1.0" encoding="UTF-8"?>
            <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0"
                xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0"
                xmlns:draw="urn:oasis:names:tc:opendocument:xmlns:drawing:1.0"
                xmlns:svg="urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0"
                xmlns:fo="urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0"
                office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.text">
              <office:styles><style:default-style style:family="paragraph">
                  <style:text-properties fo:font-family="'Liberation Serif'" fo:font-size="12pt"/></style:default-style>
                <style:style style:name="Standard" style:family="paragraph"/></office:styles>
              <office:automatic-styles>
                <style:style style:name="Outer" style:family="graphic"><style:graphic-properties style:wrap="none"
                  style:vertical-pos="top" style:vertical-rel="paragraph" style:horizontal-pos="left"
                  style:horizontal-rel="paragraph" fo:padding="0cm" fo:border="none"/></style:style>
                <style:page-layout style:name="pm1"><style:page-layout-properties
                fo:page-width="21.001cm" fo:page-height="29.7cm" fo:margin-top="2cm" fo:margin-bottom="2cm"
                fo:margin-left="2cm" fo:margin-right="2cm"/></style:page-layout></office:automatic-styles>
              <office:master-styles><style:master-page style:name="Standard" style:page-layout-name="pm1"/></office:master-styles>
              <office:body><office:text>
                <text:p text:style-name="Standard"><draw:frame draw:style-name="Outer" text:anchor-type="paragraph"
                    svg:width="200pt"><draw:text-box fo:min-height="50pt">
                  <text:p text:style-name="Standard"><draw:frame draw:style-name="Outer" text:anchor-type="paragraph"
                    svg:width="200pt" svg:height="100pt"><draw:text-box><text:p text:style-name="Standard"/></draw:text-box>
                    </draw:frame>Caption</text:p></draw:text-box></draw:frame></text:p>
                <text:p text:style-name="Standard">After</text:p>
              </office:text></office:body>
            </office:document>
            """), "caption.fodt");

        double top = 72 * 2 / 2.54;
        words.Single(word => word.Text == "Caption").Baseline.ShouldBeInRange(top + 100, top + 114);
        words.Single(word => word.Text == "After").Baseline.ShouldBeGreaterThan(top + 114);
    }
}
