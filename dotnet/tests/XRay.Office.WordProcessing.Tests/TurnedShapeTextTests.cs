using System.Xml.Linq;
using XRay.Office.Core.Units;
using XRay.Office.TestKit;
using XRay.Office.WordProcessing.Layout;
using XRay.Office.WordProcessing.Ooxml;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A shape's text that runs up or down the page, and a shape's outline that is turned over.
/// </summary>
public sealed class TurnedShapeTextTests
{
    private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string V = "urn:schemas-microsoft-com:vml";
    private const string Wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Wps = "http://schemas.microsoft.com/office/word/2010/wordprocessingShape";
    private const string Wpg = "http://schemas.microsoft.com/office/word/2010/wordprocessingGroup";

    /// <summary><c>wps:bodyPr/@vert</c>, in a shape and in a group's member.</summary>
    [Theory]
    [InlineData("horz", CellTextDirection.LeftToRight)]
    [InlineData("vert", CellTextDirection.TopToBottomRightToLeft)]
    [InlineData("eaVert", CellTextDirection.TopToBottomRightToLeft)]
    [InlineData("vert270", CellTextDirection.BottomToTopLeftToRight)]
    public void ADrawingsBodyStatesTheDirection(string vert, CellTextDirection expected)
    {
        Shape("", vert)[0].TextDirection.ShouldBe(expected);
        Grouped("", "", vert)[1].TextDirection.ShouldBe(expected);
    }

    /// <summary>VML's <c>layout-flow</c>, which is downwards unless the alternate says up.</summary>
    [Theory]
    [InlineData("", CellTextDirection.LeftToRight)]
    [InlineData("layout-flow:vertical", CellTextDirection.TopToBottomRightToLeft)]
    [InlineData("layout-flow:vertical;mso-layout-flow-alt:bottom-to-top", CellTextDirection.BottomToTopLeftToRight)]
    public void AVmlTextBoxStatesTheDirection(string style, CellTextDirection expected)
        => DocxVmlFrames.ReadAll(
            XElement.Parse(
                $"""
                <w:pict xmlns:w="{W}" xmlns:v="{V}"><v:rect style="position:absolute;width:20pt;height:144pt">
                <v:textbox style="{style}"><w:txbxContent/></v:textbox></v:rect></w:pict>
                """),
            0, null, _ => []).ShouldHaveSingleItem().TextDirection.ShouldBe(expected);

    /// <summary>
    /// The words of a turned text break at the box's height: a line as long as the box is tall stays one
    /// line in a box narrower than any of its words.
    /// </summary>
    [Fact]
    public void ATurnedTextBreaksAtTheBoxsHeight()
    {
        PlacedFrame frame = MiniDocx.Layout(
            $"""
            <w:p><w:r><w:drawing xmlns:wp="{Wp}" xmlns:a="{A}" xmlns:wps="{Wps}">
              <wp:anchor behindDoc="0" layoutInCell="1" allowOverlap="1" simplePos="0" relativeHeight="2">
                <wp:simplePos x="0" y="0"/>
                <wp:positionH relativeFrom="column"><wp:posOffset>0</wp:posOffset></wp:positionH>
                <wp:positionV relativeFrom="paragraph"><wp:posOffset>0</wp:posOffset></wp:positionV>
                <wp:extent cx="381000" cy="2540000"/><wp:wrapNone/><wp:docPr id="1" name="S"/>
                <a:graphic><a:graphicData uri="{Wps}"><wps:wsp>
                  <wps:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="381000" cy="2540000"/></a:xfrm>
                    <a:prstGeom prst="rect"/></wps:spPr>
                  <wps:txbx><w:txbxContent><w:p><w:r><w:t>Airplane design groups</w:t></w:r></w:p></w:txbxContent></wps:txbx>
                  <wps:bodyPr vert="vert270"/></wps:wsp></a:graphicData></a:graphic>
              </wp:anchor></w:drawing></w:r></w:p>
            """).Pages[0].Frames.ShouldHaveSingleItem();

        frame.Content.ShouldNotBeNull().Lines.Count.ShouldBe(1);
        frame.Content.Area.Width.Points.ShouldBeGreaterThan(150);

        // About the same middle as the box, which is what it is turned about.
        (frame.Content.Area.X + (frame.Content.Area.Width / 2)).Points.ShouldBe(
            (frame.Area.X + (frame.Area.Width / 2)).Points, 0.5);
    }

    /// <summary>
    /// <c>flipH</c> and <c>flipV</c> turn the outline over, which is what points a callout's tail.
    /// </summary>
    [Fact]
    public void AFlippedShapesOutlineIsTurnedOver()
    {
        PageFrame across = Shape("flipH=\"1\"", "horz")[0];
        across.MirrorsOutlineAcross.ShouldBeTrue();
        across.MirrorsOutlineDown.ShouldBeFalse();
        Shape("flipV=\"1\"", "horz")[0].MirrorsOutlineDown.ShouldBeTrue();
    }

    /// <summary>
    /// A group's flip reaches its members, a member's own flip undoes it, and a turned member of a
    /// flipped group turns the other way.
    /// </summary>
    [Fact]
    public void AGroupsFlipIsComposedWithItsMembers()
    {
        Grouped("flipH=\"1\"", "", "horz")[1].MirrorsOutlineAcross.ShouldBeTrue();
        Grouped("flipH=\"1\"", "flipH=\"1\"", "horz")[1].MirrorsOutlineAcross.ShouldBeFalse();

        PageFrame turned = Grouped("flipH=\"1\"", "rot=\"1800000\"", "horz")[1];
        turned.MirrorsOutlineAcross.ShouldBeTrue();
        turned.RotationDegrees.ShouldBe(330, 0.001);
    }

    /// <summary>And it is what is drawn: an arrow flipped across is painted pointing left.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheOutlineIsPaintedTurnedOver(bool flipped)
    {
        PlacedFrame placed = new(
            new PageFrame
            {
                Preset = "homePlate",
                Fill = Core.Graphics.Colour.Black,
                MirrorsOutlineAcross = flipped,
                Size = new Core.Geometry.DocSize(Length.FromPoints(100), Length.FromPoints(50)),
            },
            new Core.Geometry.DocRect(
                Length.Zero, Length.Zero, Length.FromPoints(100), Length.FromPoints(50)));

        PathSink sink = new();
        LaidOutPage page = MiniDocx.Layout("<w:p/>").Pages[0] with { Frames = [placed] };
        PageDrawing.Draw(page, [], sink);

        // The plate's point is the one corner halfway down.
        sink.Points.Single(point => Math.Abs(point.Y.Points - 25) < 0.01).X.Points
            .ShouldBe(flipped ? 0 : 100, 0.01);
    }

    private static IReadOnlyList<PageFrame> Shape(string transformation, string vert)
        => Read($"""<a:graphicData>{Member(transformation, vert)}</a:graphicData>""");

    private static IReadOnlyList<PageFrame> Grouped(string group, string member, string vert)
        => Read($"""
            <a:graphicData><wpg:wgp><wpg:grpSpPr><a:xfrm {group}>
              <a:off x="0" y="0"/><a:ext cx="914400" cy="914400"/><a:chOff x="0" y="0"/><a:chExt cx="914400" cy="914400"/>
            </a:xfrm></wpg:grpSpPr>{Member(member, vert)}</wpg:wgp></a:graphicData>
            """);

    private static string Member(string transformation, string vert) => $"""
        <wps:wsp><wps:spPr><a:xfrm {transformation}><a:off x="0" y="0"/><a:ext cx="914400" cy="457200"/></a:xfrm>
          <a:prstGeom prst="wedgeRectCallout"/></wps:spPr>
          <wps:txbx><w:txbxContent><w:p/></w:txbxContent></wps:txbx><wps:bodyPr vert="{vert}"/></wps:wsp>
        """;

    private static IReadOnlyList<PageFrame> Read(string graphicData)
        => DocxFrames.ReadAll(
            XElement.Parse(
                $"""
                <w:drawing xmlns:w="{W}" xmlns:wp="{Wp}" xmlns:a="{A}" xmlns:wps="{Wps}" xmlns:wpg="{Wpg}">
                  <wp:anchor><wp:extent cx="914400" cy="914400"/><wp:wrapNone/>
                    <a:graphic>{graphicData}</a:graphic></wp:anchor></w:drawing>
                """),
            _ => [], anchorOffset: 0, pictures: null);

    private sealed class PathSink : Core.Graphics.IDrawingSink
    {
        public List<Core.Geometry.DocPoint> Points { get; } = [];

        public void FillPath(
            Core.Graphics.GraphicsPath path, Core.Graphics.Paint paint,
            Core.Graphics.FillRule rule = Core.Graphics.FillRule.NonZero)
            => Points.AddRange(path.Commands
                .Where(command => command.Verb is Core.Graphics.PathVerb.MoveTo or Core.Graphics.PathVerb.LineTo)
                .Select(command => command.Point).Distinct());

        public void BeginPage(Core.Geometry.DocSize size) { }
        public void EndPage() { }
        public void Save() { }
        public void Restore() { }
        public void Transform(Core.Geometry.AffineTransform transform) { }
        public void ClipPath(
            Core.Graphics.GraphicsPath path, Core.Graphics.FillRule rule = Core.Graphics.FillRule.NonZero) { }
        public void StrokePath(Core.Graphics.GraphicsPath path, Core.Graphics.Stroke stroke) { }
        public void DrawGlyphRun(Core.Graphics.GlyphRun run, Core.Graphics.Paint paint) { }
        public void DrawImage(Core.Graphics.RasterImage image, Core.Geometry.DocRect destination, double opacity = 1.0) { }
        public void BeginTransparencyGroup(double opacity) { }
        public void EndTransparencyGroup() { }
    }
}
