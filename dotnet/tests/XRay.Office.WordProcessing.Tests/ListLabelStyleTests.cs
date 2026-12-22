using System.Text;
using XRay.Office.Core.Documents;
using XRay.Office.Core.Graphics;
using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>What a list label looks like, and where the text after it starts.</summary>
public sealed class ListLabelStyleTests
{
    /// <summary>
    /// The level's <c>w:rPr</c> is a character style on the label, so what it states about weight and
    /// colour beats the paragraph mark's.
    /// </summary>
    /// <remarks>Labels drawn regular where the reference draws them bold, and the other way (words-19).</remarks>
    [Theory]
    [InlineData("<w:b/>", "", 700)]
    [InlineData("<w:b w:val=\"0\"/>", "<w:b/>", 400)]
    [InlineData("", "<w:b/>", 700)]
    [InlineData("", "", 400)]
    public void TheLevelsWeightIsTheLabels(string level, string mark, int weight)
        => Label(level, mark, "decimal", "%1.").Font.ShouldNotBeNull().Weight.ShouldBe(weight);

    /// <summary>And its colour, <c>auto</c> included.</summary>
    [Theory]
    [InlineData("""<w:color w:val="FF0000"/>""", 255, 0, 0, 255)]
    [InlineData("""<w:color w:val="auto"/>""", 0, 0, 0, 255)]
    [InlineData("", 0, 0, 255, 255)]
    public void TheLevelsColourIsTheLabels(string level, int red, int green, int blue, int alpha)
        => Label(level, """<w:color w:val="0000FF"/>""", "decimal", "%1.")
            .Colour.ShouldBe(new Colour((byte)red, (byte)green, (byte)blue, (byte)alpha));

    /// <summary>
    /// The tab after an RTF label stops at the first stop past the label, inside the hanging indent or not.
    /// </summary>
    /// <remarks>
    /// macOS writes every list as <c>\tx220\tx720\li720\fi-720</c>. The text of its items was at the
    /// indent, half an inch right of where Word and LibreOffice put it (misc-07).
    /// </remarks>
    [Theory]
    [InlineData(@"\tx220\tx720\li720\fi-720", 11)]
    [InlineData(@"\li720\fi-720", 36)]
    [InlineData(@"\tx1440\li720\fi-720", 36)]
    public void AnRtfLabelsTabGoesToTheNextStop(string paragraph, double textAt)
    {
        string rtf = @"{\rtf1\ansi\deff0{\fonttbl{\f0 Liberation Serif;}}\paperw12240\paperh15840\margl1440\margr1440"
            + @"{\*\listtable{\list\listtemplateid1{\listlevel\levelnfc23\levelstartat1\levelfollow0{\leveltext\'01-;}{\levelnumbers;}}\listid1}}"
            + @"{\*\listoverridetable{\listoverride\listid1\listoverridecount0\ls1}}"
            + $@"\pard{paragraph}\ls1\ilvl0\f0\fs24 {{\listtext\tab -\tab }}Item\par}}";

        List<TestKit.DrawnWord> words = ParagraphFrameTests.Draw(Encoding.ASCII.GetBytes(rtf), "list.rtf");
        words.Single(word => word.Text == "Item").Left.ShouldBe(72 + textAt, 0.3);
    }

    private static PageLabel Label(string level, string mark, string kind, string text)
        => MiniDocx.Layout(
            $"""
            <w:p><w:pPr><w:numPr><w:ilvl w:val="0"/><w:numId w:val="1"/></w:numPr><w:rPr>{mark}</w:rPr></w:pPr>
            <w:r><w:t>Item</w:t></w:r></w:p>
            """,
            numbering: $"""
                <w:abstractNum w:abstractNumId="1"><w:lvl w:ilvl="0"><w:start w:val="1"/><w:numFmt w:val="{kind}"/>
                <w:lvlText w:val="{text}"/><w:pPr><w:ind w:left="720" w:hanging="360"/></w:pPr>
                <w:rPr>{level}</w:rPr></w:lvl></w:abstractNum>
                <w:num w:numId="1"><w:abstractNumId w:val="1"/></w:num>
                """).Paragraphs.ShouldHaveSingleItem().Label.ShouldNotBeNull();
}
