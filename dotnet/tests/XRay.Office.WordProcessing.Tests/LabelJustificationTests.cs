using System.Text;
using XRay.Office.Core.Documents;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A list level says which part of its label stands where the item's first line would start.
/// </summary>
/// <remarks>
/// Word's templates set every third level, the roman one, to the right. Drawn from the left, a label wider
/// than its hanging indent also pushed the item's text to the next tab stop (<c>rtf/list_complex.rtf</c>).
/// </remarks>
public sealed class LabelJustificationTests
{
    /// <summary>
    /// The label's end, middle or start is 90 pt from the page's edge, and the text at 99 in all three.
    /// </summary>
    [Theory]
    [InlineData("right", 1)]
    [InlineData("center", 0.5)]
    [InlineData("left", 0)]
    public void ADocxLevelSaysWhere(string justification, double share)
    {
        const string body = """<w:p><w:pPr><w:numPr><w:ilvl w:val="0"/><w:numId w:val="1"/></w:numPr></w:pPr><w:r><w:t>Item</w:t></w:r></w:p>""";
        string numbering = $"""
            <w:abstractNum w:abstractNumId="0"><w:lvl w:ilvl="0"><w:start w:val="1"/><w:numFmt w:val="lowerRoman"/>
            <w:lvlText w:val="%1."/><w:lvlJc w:val="{justification}"/>
            <w:pPr><w:ind w:left="540" w:hanging="180"/></w:pPr></w:lvl></w:abstractNum>
            <w:num w:numId="1"><w:abstractNumId w:val="0"/></w:num>
            """;

        Check(ParagraphFrameTests.Draw(MiniDocx.Build(body, numbering: numbering).ToArray(), "jc.docx"), share);
    }

    /// <summary>An RTF says it in its list table, which the paragraph reaches through <c>\ls</c>.</summary>
    [Theory]
    [InlineData(2, 1)]
    [InlineData(1, 0.5)]
    [InlineData(0, 0)]
    public void AnRtfListTableSaysWhere(int justification, double share)
    {
        string rtf = @"{\rtf1\ansi\deff0{\fonttbl{\f0\froman Liberation Serif;}}"
            + @"{\*\listtable{\list{\listlevel\levelnfc2\leveljc0\leveljcn" + justification
            + @"\levelfollow0{\leveltext\'02\'00.;}{\levelnumbers\'01;}}\listid77}}"
            + @"{\*\listoverridetable{\listoverride\listid77\listoverridecount0\ls5}}"
            + @"\margl1440\margr1440\pard\plain\fs20{\listtext i.\tab}\ls5\fi-180\li540{\f0 Item}\par}";

        Check(ParagraphFrameTests.Draw(Encoding.ASCII.GetBytes(rtf), "jc.rtf"), share);
    }

    /// <summary>An ODF level in label-alignment mode says it as <c>fo:text-align</c>.</summary>
    [Theory]
    [InlineData("end", 1)]
    [InlineData("center", 0.5)]
    [InlineData("start", 0)]
    public void AnOdfLevelSaysWhere(string alignment, double share)
    {
        string document = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0"
                xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0"
                xmlns:fo="urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0"
                office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.text"><office:automatic-styles>
            <style:page-layout style:name="pm"><style:page-layout-properties fo:page-width="612pt" fo:page-height="792pt"
                fo:margin-left="72pt" fo:margin-right="72pt" fo:margin-top="72pt" fo:margin-bottom="72pt"/></style:page-layout>
            <text:list-style style:name="L1"><text:list-level-style-number text:level="1" style:num-format="i"
                style:num-suffix="."><style:list-level-properties fo:text-align="{alignment}"
                text:list-level-position-and-space-mode="label-alignment"><style:list-level-label-alignment
                text:label-followed-by="listtab" text:list-tab-stop-position="27pt" fo:text-indent="-9pt"
                fo:margin-left="27pt"/></style:list-level-properties></text:list-level-style-number></text:list-style>
            </office:automatic-styles><office:master-styles><style:master-page style:name="Standard"
                style:page-layout-name="pm"/></office:master-styles><office:body><office:text>
            <text:list text:style-name="L1"><text:list-item><text:p>Item</text:p></text:list-item></text:list>
            </office:text></office:body></office:document>
            """;

        Check(ParagraphFrameTests.Draw(Encoding.UTF8.GetBytes(document), "jc.fodt"), share);
    }

    /// <summary>A DOC level's <c>jc</c> is the low two bits of the byte its other flags share.</summary>
    [Fact]
    public void ADocLevelStatesItInItsFlags()
        => Ww8ListLevelTests.ParseLevel(follow: 0, paragraphProperties: [], flags: 0x0E)
            .Justification.ShouldBe((byte)2);

    private static void Check(IEnumerable<DrawnWord> words, double share)
    {
        DrawnWord[] drawn = [.. words];
        DrawnWord label = drawn.Single(word => word.Text == "i.");

        (label.Left + (share * (label.Right - label.Left))).ShouldBe(90, 0.3);
        drawn.Single(word => word.Text == "Item").Left.ShouldBe(99, 0.3);
    }
}
