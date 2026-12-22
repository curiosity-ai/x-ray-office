using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// Changing a labelled paragraph's spacing leaves its indents where they were.
/// </summary>
/// <remarks>
/// <c>PageParagraph.Format</c> answers with the label's room in it, so writing it back charges for the
/// label twice. It happened to the first item of a cell or a text box, to the edge of two items of one
/// list, and to a framed one: each stood further right than its neighbours (words-05, misc-06).
/// </remarks>
public sealed class SpacedLabelTests
{
    private const string Numbering = """
        <w:abstractNum w:abstractNumId="1"><w:lvl w:ilvl="0"><w:start w:val="1"/><w:numFmt w:val="decimal"/>
          <w:lvlText w:val="%1."/><w:pPr><w:ind w:left="720" w:hanging="360"/></w:pPr></w:lvl></w:abstractNum>
        <w:num w:numId="1"><w:abstractNumId w:val="1"/></w:num>
        """;

    [Fact]
    public void TheItemsOfAnAutomaticallySpacedListLineUp()
        => Lefts(Item("One") + Item("Two") + Item("Three")).ShouldBe([108, 108, 108], 0.1);

    [Fact]
    public void SoDoTheItemsOfACell()
    {
        double[] lefts = Lefts(
            $"""
            <w:tbl><w:tblPr><w:tblW w:w="5000" w:type="dxa"/><w:tblLayout w:type="fixed"/>
              <w:tblCellMar><w:left w:w="0" w:type="dxa"/></w:tblCellMar></w:tblPr>
              <w:tblGrid><w:gridCol w:w="5000"/></w:tblGrid>
              <w:tr><w:tc><w:tcPr><w:tcW w:w="5000" w:type="dxa"/></w:tcPr>{Item("One")}{Item("Two")}</w:tc></w:tr>
            </w:tbl><w:p/>
            """);
        lefts.ShouldBe([108, 108], 0.1);
    }

    [Fact]
    public void AndAFramedItem()
        => Lefts(Item("One", """<w:framePr w:w="4000" w:hAnchor="margin" w:vAnchor="page" w:x="1" w:y="6000"/>""") + "<w:p/>")
            .ShouldBe([108], 0.2);

    private static string Item(string text, string properties = "") => $"""
        <w:p><w:pPr>{properties}<w:numPr><w:ilvl w:val="0"/><w:numId w:val="1"/></w:numPr>
          <w:spacing w:before="100" w:beforeAutospacing="1" w:after="100" w:afterAutospacing="1"/></w:pPr>
          <w:r><w:t>{text}</w:t></w:r></w:p>
        """;

    private static double[] Lefts(string body)
        => [.. ParagraphFrameTests.Draw(MiniDocx.Build(body, numbering: Numbering).ToArray(), "labels.docx")
            .Where(word => word.Text.TrimStart('1', '.') is "One" or "Two" or "Three").Select(word => word.Left)];
}
