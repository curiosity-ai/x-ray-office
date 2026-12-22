using XRay.Office.Core.Geometry;
using XRay.Office.Core.Units;
using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A drawing aligned against the line hangs from, straddles or stands on the line's top edge.
/// </summary>
/// <remarks>
/// Measured on a 72 x 36 pt shape anchored to a line at 187 pt: 26.8.4.1 and 27.2 beta 1 both draw it at 187 for
/// <c>top</c>, 169 for <c>center</c> and 151 for <c>bottom</c>, and 20 pt of <c>distB</c> lift the last to 131.
/// </remarks>
public sealed class FrameLineAlignmentTests
{
    [Theory]
    [InlineData("top", 0, 0)]
    [InlineData("center", 0, -18)]
    [InlineData("bottom", 0, -36)]
    [InlineData("top", 254000, 20)]
    [InlineData("bottom", 254000, -56)]
    public void TheAlignmentIsAgainstTheLinesTopEdge(string align, int distance, int expected)
    {
        LaidOutPage page = MiniDocx.Layout(Body(align, distance)).Pages[0];
        PlacedLine anchor = page.Lines.First(line => line.ParagraphIndex == 10);

        Length top = page.Frames.Single().Area.Y - (page.BodyArea.Y + anchor.Top);

        top.Points.ShouldBe(expected, 0.1);
    }

    /// <summary>It is the line holding the anchor that counts, not the paragraph's first.</summary>
    [Fact]
    public void AnAnchorFurtherDownTheParagraphHangsFromItsOwnLine()
    {
        const string Before = "<w:r><w:t>one</w:t><w:br/><w:t>two</w:t><w:br/><w:t>three</w:t><w:br/></w:r>";
        LaidOutPage page = MiniDocx.Layout(Body("top", 0, Before)).Pages[0];
        PlacedLine[] lines = [.. page.Lines.Where(line => line.ParagraphIndex == 10)];

        lines.Length.ShouldBe(4);
        (page.Frames.Single().Area.Y - (page.BodyArea.Y + lines[3].Top)).Points.ShouldBe(0, 0.1);
    }

    /// <summary>
    /// A drawing that pushes its own anchor on to the next line stays on the line the anchor had without it.
    /// </summary>
    [Fact]
    public void ADrawingDoesNotFollowTheAnchorItDisplaces()
    {
        string text = "<w:r><w:t>" + string.Concat(Enumerable.Repeat("word ", 14)) + "</w:t></w:r>";
        LaidOutPage page = MiniDocx.Layout(Body("top", 0, text)).Pages[0];

        page.Lines.Count(line => line.ParagraphIndex == 10).ShouldBeGreaterThan(1);
        (page.Frames.Single().Area.Y
            - (page.BodyArea.Y + page.Lines.First(line => line.ParagraphIndex == 10).Top)).Points
            .ShouldBe(0, 0.1);
    }

    private static string Body(string align, int distance, string before = "")
        => string.Concat(Enumerable.Repeat("<w:p><w:r><w:t>one</w:t></w:r></w:p>", 10))
           + $"""
              <w:p xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing"
                   xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"
                   xmlns:wps="http://schemas.microsoft.com/office/word/2010/wordprocessingShape">
              {before}<w:r><w:t>anchor</w:t></w:r><w:r><w:drawing>
              <wp:anchor distT="{distance}" distB="{distance}" distL="0" distR="0" simplePos="0" relativeHeight="2"
                         behindDoc="0" locked="0" layoutInCell="1" allowOverlap="1">
              <wp:simplePos x="0" y="0"/>
              <wp:positionH relativeFrom="column"><wp:posOffset>3657600</wp:posOffset></wp:positionH>
              <wp:positionV relativeFrom="line"><wp:align>{align}</wp:align></wp:positionV>
              <wp:extent cx="914400" cy="457200"/><wp:wrapSquare wrapText="bothSides"/>
              <wp:docPr id="1" name="s"/>
              <a:graphic><a:graphicData uri="http://schemas.microsoft.com/office/word/2010/wordprocessingShape">
              <wps:wsp><wps:cNvSpPr/><wps:spPr>
              <a:xfrm><a:off x="0" y="0"/><a:ext cx="914400" cy="457200"/></a:xfrm>
              <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              <a:solidFill><a:srgbClr val="FF0000"/></a:solidFill>
              </wps:spPr><wps:bodyPr/></wps:wsp></a:graphicData></a:graphic>
              </wp:anchor></w:drawing></w:r></w:p>
              """;
}
