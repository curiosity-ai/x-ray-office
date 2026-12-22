using XRay.Office.Core.Geometry;
using XRay.Office.Presentations.Layout;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// Which way a flipped shape's text runs.
/// </summary>
/// <remarks>
/// LibreOffice 26.8.4.1's own PDFs of the same markup: a shape mirrored top to bottom sets its
/// text upside down, one mirrored left to right does not, and a flip on the group around a shape
/// counts as one on the shape. The text never reads backwards.
/// </remarks>
public class SlideFlippedTextTests
{
    private static AffineTransform Direction(string shapes)
        => SyntheticSlide.LayOut(shapes).Shapes.ShouldHaveSingleItem().Text.ShouldNotBeNull().Transform;

    private static string Flipped(string attributes, double x = 100, double y = 100)
        => SyntheticSlide.Shape(
            SyntheticSlide.Transform(x, y, 200, 100, attributes),
            text: SyntheticSlide.Body("<a:p><a:r><a:rPr lang=\"en-US\" sz=\"1800\"/><a:t>Ab</a:t></a:r></a:p>"));

    [Theory]
    [InlineData("", 0)]
    [InlineData("flipH=\"1\"", 0)]
    [InlineData("flipV=\"1\"", 180)]
    [InlineData("flipH=\"1\" flipV=\"1\"", 180)]
    [InlineData("rot=\"10800000\" flipV=\"1\"", 0)]
    [InlineData("rot=\"5400000\" flipH=\"1\"", 90)]
    [InlineData("rot=\"5400000\" flipV=\"1\"", 270)]
    public void AVerticalFlipTurnsTheTextAndAHorizontalOneDoesNot(string attributes, double degrees)
        => Turned(Direction(Flipped(attributes)), degrees);

    [Theory]
    [InlineData("flipH=\"1\"", 0)]
    [InlineData("flipV=\"1\"", 180)]
    public void AFlippedGroupTurnsItsChildrensText(string attributes, double degrees)
        => Turned(
            Direction(
                "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"9\" name=\"g\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr>"
                + $"<a:xfrm {attributes}><a:off x=\"0\" y=\"0\"/><a:ext cx=\"{SyntheticSlide.Emu(400)}\" cy=\"{SyntheticSlide.Emu(300)}\"/>"
                + $"<a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"{SyntheticSlide.Emu(400)}\" cy=\"{SyntheticSlide.Emu(300)}\"/></a:xfrm>"
                + $"</p:grpSpPr>{Flipped("")}</p:grpSp>"),
            degrees);

    [Fact]
    public void ATurnedTextStartsAtTheOppositeCornerOfTheShape()
    {
        // The first line of an upside-down body is at the bottom right: the text rectangle turned
        // with the words rather than being left where the unflipped shape had it.
        PlacedText text = SyntheticSlide.LayOut(Flipped("flipV=\"1\"")).Shapes[0].Text!;
        DocPoint origin = ShapeTransform.Apply(text.Transform, text.Runs[0].Run.Origin);

        origin.X.Points.ShouldBe(300, 0.1);
        origin.Y.Points.ShouldBeGreaterThan(150);
        origin.Y.Points.ShouldBeLessThan(200);
    }

    private static void Turned(AffineTransform transform, double degrees)
    {
        double radians = degrees * Math.PI / 180;

        transform.A.ShouldBe(Math.Cos(radians), 1e-6);
        transform.B.ShouldBe(Math.Sin(radians), 1e-6);
        ((transform.A * transform.D) - (transform.B * transform.C)).ShouldBe(1, 1e-6);
    }
}
