using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A picture wider than its line is the first thing on the line it opens, and what follows it starts the next one
/// at the margin (words-15).
/// </summary>
public sealed class WideObjectLineTests
{
    private const string Ns =
        "xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\" "
        + "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" "
        + "xmlns:wps=\"http://schemas.microsoft.com/office/word/2010/wordprocessingShape\"";

    /// <summary>
    /// Read off 26.8.4.1: a floating box anchored in front of it neither takes a line of its own nor moves it,
    /// and the seven blanks behind it stay on its line.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ItsLineIsNotLeftEmpty(bool floats)
    {
        string anchored = Shape("<wp:anchor behindDoc=\"0\"><wp:simplePos x=\"0\" y=\"0\"/>"
            + "<wp:positionH relativeFrom=\"column\"><wp:posOffset>0</wp:posOffset></wp:positionH>"
            + "<wp:positionV relativeFrom=\"paragraph\"><wp:posOffset>0</wp:posOffset></wp:positionV>", 1000, "wp:anchor");
        string wide = Shape("<wp:inline>", 468 + 5, "wp:inline");

        List<DrawnWord> words = ParagraphFrameTests.Draw(
            MiniDocx.Build(
                $"<w:p>{(floats ? anchored : "")}{wide}<w:r><w:t xml:space=\"preserve\">       Volume</w:t></w:r></w:p>")
                .ToArray(),
            "wide.docx");

        DrawnWord behind = words.Single(word => word.Text.Trim() == "Volume");
        behind.Left.ShouldBe(72, 0.2);
        behind.Baseline.ShouldBe(154.55, 0.3);
    }

    private static string Shape(string placement, int points, string end)
        => $"""
           <w:r><w:drawing {Ns}>{placement}<wp:extent cx="{points * 12700}" cy="914400"/>{(end == "wp:anchor" ? "<wp:wrapNone/>" : "")}
             <wp:docPr id="1" name="s"/><a:graphic><a:graphicData uri="http://schemas.microsoft.com/office/word/2010/wordprocessingShape">
             <wps:wsp><wps:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="{points * 12700}" cy="914400"/></a:xfrm>
             <a:prstGeom prst="rect"/></wps:spPr></wps:wsp></a:graphicData></a:graphic></{end}></w:drawing></w:r>
           """;
}
