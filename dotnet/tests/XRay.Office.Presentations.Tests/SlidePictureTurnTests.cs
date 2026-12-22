using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.Presentations.Layout;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// A picture turns and mirrors with its shape.
/// </summary>
/// <remarks>
/// Checked by where the picture's own corners land, because that is the whole claim: the
/// destination rectangle and the clip were right all along, and an upright picture inside a
/// rotated clip passes any test that asks for bounds. LibreOffice 26.8.4.1 puts the corners in the
/// same places over the flips and four angles.
/// </remarks>
public class SlidePictureTurnTests
{
    private const double Tolerance = 0.05;

    /// <summary>The slide positions of an image's top-left and top-right corners.</summary>
    private static (DocPoint TopLeft, DocPoint TopRight) Corners(PlacedPicture picture) => (
        ShapeTransform.Apply(picture.Turn, new DocPoint(picture.Destination.Left, picture.Destination.Top)),
        ShapeTransform.Apply(picture.Turn, new DocPoint(picture.Destination.Right, picture.Destination.Top)));

    [Theory]
    [InlineData("", 100, 100, 300, 100)]
    [InlineData("rot=\"5400000\"", 250, 50, 250, 250)]
    [InlineData("rot=\"10800000\"", 300, 200, 100, 200)]
    [InlineData("flipH=\"1\"", 300, 100, 100, 100)]
    [InlineData("flipV=\"1\"", 100, 200, 300, 200)]
    // The flip comes first and the rotation turns the result.
    [InlineData("rot=\"5400000\" flipH=\"1\"", 250, 250, 250, 50)]
    public void APicturesCornersFollowItsShape(
        string attributes, double left, double top, double right, double bottom)
    {
        LaidOutSlide slide = SyntheticSlide.LayOut(
            SyntheticSlide.Picture(SyntheticSlide.Transform(100, 100, 200, 100, attributes)),
            image: SyntheticSlide.FourColours);

        (DocPoint topLeft, DocPoint topRight) =
            Corners(slide.Shapes.ShouldHaveSingleItem().Picture.ShouldNotBeNull());

        topLeft.X.Points.ShouldBe(left, Tolerance);
        topLeft.Y.Points.ShouldBe(top, Tolerance);
        topRight.X.Points.ShouldBe(right, Tolerance);
        topRight.Y.Points.ShouldBe(bottom, Tolerance);
    }

    [Fact]
    public void AnUprightPictureIsDrawnWithoutATransform()
    {
        // Nearly every picture, and a transform per picture would be a state stack per picture.
        LaidOutSlide slide = SyntheticSlide.LayOut(
            SyntheticSlide.Picture(SyntheticSlide.Transform(100, 100, 200, 100)),
            image: SyntheticSlide.FourColours);

        slide.Shapes[0].Picture!.Turn.IsIdentity.ShouldBeTrue();
    }

    [Fact]
    public void ThePageDrawsThePictureThroughItsTurn()
    {
        LaidOutSlide slide = SyntheticSlide.LayOut(
            SyntheticSlide.Picture(SyntheticSlide.Transform(100, 100, 200, 100, "rot=\"5400000\"")),
            image: SyntheticSlide.FourColours);

        TestKit.PlacedDrawingSink sink = new();
        SlideDrawing.Draw(slide, sink);

        DocRect drawn = sink.Images.ShouldHaveSingleItem().Destination;
        drawn.Left.Points.ShouldBe(150, Tolerance);
        drawn.Top.Points.ShouldBe(50, Tolerance);
        drawn.Width.Points.ShouldBe(100, Tolerance);
        drawn.Height.Points.ShouldBe(200, Tolerance);
    }

    [Theory]
    [InlineData("<a:fillRect l=\"-50000\" r=\"-50000\"/>", "", -0.5, 0, -0.5, 0)]
    [InlineData("<a:fillRect l=\"25000\" t=\"10000\"/>", "", 0.25, 0.1, 0, 0)]
    // Half the image across the whole shape is the whole image across twice it.
    [InlineData("<a:fillRect/>", "<a:srcRect l=\"50000\"/>", -1, 0, 0, 0)]
    public void AStretchedFillLiesWhereItsRectanglesPutIt(
        string fillRect, string sourceRect, double left, double top, double right, double bottom)
    {
        LaidOutSlide slide = SyntheticSlide.LayOut(
            SyntheticSlide.Shape(
                SyntheticSlide.Transform(100, 100, 200, 100),
                $"<a:blipFill><a:blip r:embed=\"rId2\"/>{sourceRect}<a:stretch>{fillRect}</a:stretch></a:blipFill>"),
            image: SyntheticSlide.FourColours);

        BitmapInsets insets = slide.Shapes.ShouldHaveSingleItem().Fill.ShouldBeOfType<BitmapPaint>().Insets;

        insets.Left.ShouldBe(left, 1e-9);
        insets.Top.ShouldBe(top, 1e-9);
        insets.Right.ShouldBe(right, 1e-9);
        insets.Bottom.ShouldBe(bottom, 1e-9);
    }

    /// <summary>
    /// A camera turned about its own line of sight shows the shape turned the other way. One that
    /// is tilted as well shows a projection of it, which this does not draw.
    /// </summary>
    [Theory]
    [InlineData("orthographicFront", "lat=\"0\" lon=\"0\" rev=\"16200000\"", 250, 50)]
    [InlineData("perspectiveFront", "lat=\"0\" lon=\"0\" rev=\"5400000\"", 150, 250)]
    [InlineData("isometricTopUp", "lat=\"100000\" lon=\"0\" rev=\"5400000\"", 100, 100)]
    [InlineData("legacyPerspectiveFront", "lat=\"0\" lon=\"0\" rev=\"5400000\"", 100, 100)]
    public void ACamerasRevolutionTurnsTheShapeTheOtherWay(string preset, string angles, double x, double y)
    {
        PlacedShape shape = SyntheticSlide.LayOut(SyntheticSlide.Shape(
            SyntheticSlide.Transform(100, 100, 200, 100),
            "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>"
            + $"<a:scene3d><a:camera prst=\"{preset}\"><a:rot {angles}/></a:camera><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>"))
            .Shapes.ShouldHaveSingleItem();

        DocPoint corner = shape.Outline.Commands[0].Point;
        corner.X.Points.ShouldBe(x, Tolerance);
        corner.Y.Points.ShouldBe(y, Tolerance);
    }
}
