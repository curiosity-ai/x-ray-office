using XRay.Office.Core.Graphics;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>
/// Shapes on a worksheet, from the drawing part to what the page draws.
/// </summary>
public class XlsxShapeDrawingTests
{
    private const int Inch = 914400;

    private const string Triangle =
        "<a:custGeom><a:avLst/><a:gdLst/><a:pathLst><a:path w=\"100\" h=\"100\">"
        + "<a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:lnTo><a:pt x=\"50\" y=\"0\"/></a:lnTo>"
        + "<a:lnTo><a:pt x=\"0\" y=\"100\"/></a:lnTo><a:close/></a:path></a:pathLst></a:custGeom>";

    private const string Red = "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>";

    private static string Transform(int x, int y, int width, int height, string attributes = "")
        => $"<a:xfrm {attributes}><a:off x=\"{x * Inch}\" y=\"{y * Inch}\"/>"
           + $"<a:ext cx=\"{width * Inch}\" cy=\"{height * Inch}\"/></a:xfrm>";

    private static string Shape(string properties, string rest = "", string kind = "sp")
        => $"<xdr:{kind} macro=\"\"><xdr:nvSpPr><xdr:cNvPr id=\"2\" name=\"s\"/><xdr:cNvSpPr/></xdr:nvSpPr>"
           + $"<xdr:spPr>{properties}</xdr:spPr>{rest}</xdr:{kind}>";

    /// <summary>One anchored object, an inch in from the sheet's corner.</summary>
    private static DrawnPage Draw(string anchored, int width = 2, int height = 1)
        => Workbook(anchored, width, height).Read().Drawn();

    private static SyntheticWorkbook Workbook(string anchored, int width, int height)
        => new SyntheticWorkbook().Sheet(
            "One",
            "<sheetData><row r=\"1\"><c r=\"A1\"><v>1</v></c></row></sheetData><drawing r:id=\"rId1\"/>",
            parts:
            [
                ("drawing", "drawings/drawing1.xml",
                 "<xdr:wsDr xmlns:xdr=\"http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing\" "
                 + "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" "
                 + "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">"
                 + $"<xdr:absoluteAnchor><xdr:pos x=\"{Inch}\" y=\"{Inch}\"/>"
                 + $"<xdr:ext cx=\"{width * Inch}\" cy=\"{height * Inch}\"/>{anchored}<xdr:clientData/>"
                 + "</xdr:absoluteAnchor></xdr:wsDr>"),
            ]);

    private static DrawnFill Filled(DrawnPage page, uint colour)
        => page.FilledPaths.Single(fill => fill.Paint is SolidPaint solid && solid.Colour == Colour.FromRgb(colour));

    [Fact]
    public void AShapeWithItsOwnOutlineIsNotDrawnAsItsBox()
    {
        // The path covers the left half of a box two inches wide.
        DrawnFill fill = Filled(
            Draw(Shape(Transform(1, 1, 2, 1) + Triangle + Red + "<a:ln><a:noFill/></a:ln>")), 0xFF0000);

        fill.Bounds.Width.Points.ShouldBe(72, 0.1);
        fill.Bounds.Height.Points.ShouldBe(72, 0.1);
    }

    [Fact]
    public void ContoursOfOnePathCutEachOtherOut()
    {
        // Both squares run the same way round, so the non-zero rule would fill the inner one too.
        const string Ring =
            "<a:custGeom><a:avLst/><a:gdLst/><a:pathLst><a:path w=\"4\" h=\"4\">"
            + "<a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:lnTo><a:pt x=\"4\" y=\"0\"/></a:lnTo>"
            + "<a:lnTo><a:pt x=\"4\" y=\"4\"/></a:lnTo><a:lnTo><a:pt x=\"0\" y=\"4\"/></a:lnTo><a:close/>"
            + "<a:moveTo><a:pt x=\"1\" y=\"1\"/></a:moveTo><a:lnTo><a:pt x=\"3\" y=\"1\"/></a:lnTo>"
            + "<a:lnTo><a:pt x=\"3\" y=\"3\"/></a:lnTo><a:lnTo><a:pt x=\"1\" y=\"3\"/></a:lnTo><a:close/>"
            + "</a:path></a:pathLst></a:custGeom>";

        Filled(Draw(Shape(Transform(1, 1, 2, 1) + Ring + Red)), 0xFF0000).Rule.ShouldBe(FillRule.EvenOdd);
    }

    [Fact]
    public void AnArcWithOneRadiusOfNothingMovesAlongTheOther()
    {
        // From the ellipse's left end to its middle, and back down the box's left edge.
        const string Flat =
            "<a:custGeom><a:avLst/><a:gdLst/><a:pathLst><a:path w=\"100\" h=\"100\">"
            + "<a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo>"
            + "<a:arcTo wR=\"50\" hR=\"0\" stAng=\"10800000\" swAng=\"5400000\"/>"
            + "<a:lnTo><a:pt x=\"0\" y=\"100\"/></a:lnTo><a:close/></a:path></a:pathLst></a:custGeom>";

        Filled(Draw(Shape(Transform(1, 1, 2, 1) + Flat + Red)), 0xFF0000).Bounds.Width.Points.ShouldBe(72, 0.1);
    }

    [Fact]
    public void ALevelConnectorIsDrawnWithItsArrowheadAndDash()
    {
        DrawnPage page = Draw(
            "<xdr:cxnSp macro=\"\"><xdr:nvCxnSpPr><xdr:cNvPr id=\"2\" name=\"c\"/><xdr:cNvCxnSpPr/></xdr:nvCxnSpPr>"
            + "<xdr:spPr>" + Transform(1, 1, 2, 0)
            + "<a:prstGeom prst=\"straightConnector1\"><a:avLst/></a:prstGeom>"
            + "<a:ln w=\"25400\">" + Red + "<a:prstDash val=\"dash\"/><a:tailEnd type=\"triangle\"/></a:ln>"
            + "</xdr:spPr></xdr:cxnSp>",
            height: 0);

        DrawnStroke line = page.StrokedPaths.ShouldHaveSingleItem();
        line.Bounds.Width.Points.ShouldBeInRange(120, 144);
        line.Stroke.Width.Points.ShouldBe(2, 0.01);
        line.Stroke.DashPattern.ShouldNotBeNull();

        // The head points right and ends where the connector does.
        DrawnFill head = Filled(page, 0xFF0000);
        head.Bounds.Right.ShouldBe(page.StrokedPaths[0].Bounds.X + XRay.Office.Core.Units.Length.FromInches(2));
    }

    [Fact]
    public void AShapesTextTakesTheColourOfItsStyleAndKeepsBreaksAndFields()
    {
        const string Body =
            "<xdr:txBody><a:bodyPr/><a:p><a:r><a:t>one</a:t></a:r><a:br/>"
            + "<a:fld id=\"{00000000-0000-0000-0000-000000000000}\" type=\"TxLink\"><a:t>two</a:t></a:fld>"
            + "<a:r><a:rPr>" + Red + "</a:rPr><a:t>three</a:t></a:r></a:p></xdr:txBody>";
        const string Style =
            "<xdr:style><a:lnRef idx=\"0\"><a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/></a:lnRef>"
            + "<a:fillRef idx=\"0\"><a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/></a:fillRef>"
            + "<a:effectRef idx=\"0\"><a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/></a:effectRef>"
            + "<a:fontRef idx=\"minor\"><a:srgbClr val=\"00FF00\"/></a:fontRef></xdr:style>";

        DrawnPage page = Draw(Shape(
            Transform(1, 1, 2, 1) + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>", Style + Body));

        DrawnGlyphRun Run(string text) => page.Runs.Single(run => run.Text.Contains(text, StringComparison.Ordinal));

        ((SolidPaint)Run("one").Paint).Colour.ShouldBe(Colour.FromRgb(0x00FF00));
        ((SolidPaint)Run("three").Paint).Colour.ShouldBe(Colour.FromRgb(0xFF0000));
        Run("two").Origin.Y.ShouldBeGreaterThan(Run("one").Origin.Y);
    }

    [Fact]
    public void AChildOfATurnedGroupTurnsAboutTheGroupsCentre()
    {
        // The child is the left square inch of a 2 x 1 inch group turned half round, so it is drawn
        // at the right.
        string group =
            "<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id=\"2\" name=\"g\"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr>"
            + "<xdr:grpSpPr><a:xfrm rot=\"10800000\">"
            + $"<a:off x=\"{Inch}\" y=\"{Inch}\"/><a:ext cx=\"{2 * Inch}\" cy=\"{Inch}\"/>"
            + $"<a:chOff x=\"{Inch}\" y=\"{Inch}\"/><a:chExt cx=\"{2 * Inch}\" cy=\"{Inch}\"/></a:xfrm></xdr:grpSpPr>"
            + Shape(Transform(1, 1, 1, 1) + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>" + Red)
            + "</xdr:grpSp>";

        PlacedDrawingSink turned = new();
        Workbook(group, 2, 1).Read().Pages[0].Draw(turned);
        PlacedDrawingSink straight = new();
        Workbook(group.Replace(" rot=\"10800000\"", string.Empty, StringComparison.Ordinal), 2, 1)
            .Read().Pages[0].Draw(straight);

        double Left(PlacedDrawingSink sink)
            => sink.Fills.Single(fill => fill.Paint is SolidPaint solid && solid.Colour == Colour.FromRgb(0xFF0000))
                .Bounds.X.Points;

        (Left(turned) - Left(straight)).ShouldBe(72, 0.5);
    }

    [Theory]
    [InlineData("flipH=\"1\"")]
    [InlineData("rot=\"10800000\"")]
    public void AMirroredOrTurnedPictureIsDrawnOnceAndTransformed(string attribute)
    {
        SyntheticWorkbook book = Workbook(
            "<xdr:pic><xdr:nvPicPr><xdr:cNvPr id=\"2\" name=\"p\"/><xdr:cNvPicPr/></xdr:nvPicPr>"
            + "<xdr:blipFill><a:blip r:embed=\"rId1\"/><a:stretch><a:fillRect/></a:stretch></xdr:blipFill>"
            + "<xdr:spPr>" + Transform(1, 1, 2, 1, attribute)
            + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></xdr:spPr></xdr:pic>",
            2, 1);
        book.Linked["drawings/drawing1.xml"] = ("image", "media/image1.png", SyntheticWorkbook.RedPixel);

        RecordingDrawingSink sink = new();
        book.Read().Pages[0].Draw(sink);

        sink.Pages[0].Images.Count.ShouldBe(1);
        sink.Transforms.ShouldBeGreaterThan(0);
    }
}
