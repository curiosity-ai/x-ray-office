using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A <c>w:br</c> with <c>w:clear</c> starts the next line under the floating objects beside it.
/// </summary>
/// <remarks>
/// <c>SwBreakPortion::Format</c>, <c>sw/source/core/text/porrst.cxx</c>:205. A holdover table's cover
/// clears its masthead this way, and the text after it was drawn beside and over the picture (words-04).
/// </remarks>
public sealed class ClearingBreakLayoutTests
{
    /// <summary>The object is 200 pt tall from the paragraph's top, on the left 100 pt of the text.</summary>
    [Theory]
    [InlineData("", false)]
    [InlineData("w:clear=\"none\"", false)]
    [InlineData("w:clear=\"left\"", true)]
    [InlineData("w:clear=\"right\"", false)]
    [InlineData("w:clear=\"all\"", true)]
    public void TheNextLineStartsUnderWhatTheBreakClears(string clear, bool clears)
    {
        string body = $"""
            <w:p>{Anchor}<w:r><w:t>First</w:t></w:r><w:r><w:br w:type="textWrapping" {clear}/></w:r><w:r><w:t>Second</w:t></w:r></w:p>
            """;

        List<DrawnWord> words = ParagraphFrameTests.Draw(MiniDocx.Build(body).ToArray(), "clear.docx");
        double step = words.Single(word => word.Text == "Second").Baseline
                      - words.Single(word => word.Text == "First").Baseline;

        if (clears) step.ShouldBe(200, 3);
        else step.ShouldBeLessThan(20);
    }

    /// <summary>
    /// A break with room on both sides of the object still ends the line, and clears it when nothing but
    /// the break is on the line.
    /// </summary>
    [Theory]
    [InlineData("", 10, 40)]
    [InlineData("w:clear=\"all\"", 199, 230)]
    public void AnObjectInTheMiddleIsClearedToo(string clear, double from, double to)
    {
        string anchor = Anchor.Replace(
            "<wp:posOffset>0</wp:posOffset></wp:positionH>", "<wp:align>center</wp:align></wp:positionH>",
            StringComparison.Ordinal);
        string body = $"""
            <w:p>{anchor}<w:r><w:br w:type="textWrapping" {clear}/></w:r><w:r><w:t>Second</w:t></w:r></w:p>
            """;

        DrawnWord second = ParagraphFrameTests.Draw(MiniDocx.Build(body).ToArray(), "clear.docx")
            .Single(word => word.Text == "Second");

        second.Left.ShouldBe(72, 0.5);
        (second.Baseline - 72).ShouldBeInRange(from, to);
    }

    private const string Anchor = """
        <w:r><w:drawing>
          <wp:anchor xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing"
                     behindDoc="0" layoutInCell="1" allowOverlap="1" simplePos="0" relativeHeight="2"
                     distT="0" distB="0" distL="0" distR="0">
            <wp:simplePos x="0" y="0"/>
            <wp:positionH relativeFrom="column"><wp:posOffset>0</wp:posOffset></wp:positionH>
            <wp:positionV relativeFrom="paragraph"><wp:posOffset>0</wp:posOffset></wp:positionV>
            <wp:extent cx="1270000" cy="2540000"/><wp:wrapSquare wrapText="bothSides"/><wp:docPr id="1" name="S"/>
            <a:graphic xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
              <a:graphicData uri="http://schemas.microsoft.com/office/word/2010/wordprocessingShape">
                <wps:wsp xmlns:wps="http://schemas.microsoft.com/office/word/2010/wordprocessingShape">
                  <wps:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="1270000" cy="2540000"/></a:xfrm>
                    <a:prstGeom prst="rect"/></wps:spPr><wps:bodyPr/></wps:wsp></a:graphicData></a:graphic>
          </wp:anchor></w:drawing></w:r>
        """;
}
