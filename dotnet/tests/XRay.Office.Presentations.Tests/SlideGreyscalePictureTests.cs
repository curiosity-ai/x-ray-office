using System.Text;
using XRay.Office.Core.Graphics;
using XRay.Office.Presentations.Layout;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary><c>a:grayscl</c>: a picture drawn in grey, whether it is pixels or a drawing.</summary>
public class SlideGreyscalePictureTests
{
    private static PlacedPicture Picture(byte[] image, string extension, string effects = "<a:grayscl/>")
        => SyntheticSlide.LayOut(
                SyntheticSlide.Picture(SyntheticSlide.Transform(100, 100, 200, 100), effects: effects),
                image: image, extension: extension)
            .Shapes.ShouldHaveSingleItem().Picture.ShouldNotBeNull();

    [Fact]
    public void PixelsAreMappedOntoTheRampFromBlackToWhite()
    {
        Picture(SyntheticSlide.FourColours, "png").Image!.Duotone
            .ShouldBe(new DuotoneRecolour(Colour.Black, Colour.White));
        Picture(SyntheticSlide.FourColours, "png", effects: "").Image!.Duotone.ShouldBeNull();
    }

    [Fact]
    public void ADrawingsColoursBecomeTheirLuminance()
    {
        byte[] svg = Encoding.UTF8.GetBytes(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"20\" height=\"10\">"
            + "<rect width=\"10\" height=\"10\" fill=\"#0000ff\"/>"
            + "<path d=\"M10 5H20\" stroke=\"#00ff00\" fill=\"none\"/></svg>");

        RecordingDrawingSink sink = new();
        PlacedPicture picture = Picture(svg, "svg");
        sink.BeginPage(picture.Destination.Size);
        picture.Vector!.Value.Draw(sink, picture.Destination);
        sink.EndPage();

        // 29 and 151 parts of 256 of a full channel.
        sink.Pages[0].Fills.ShouldHaveSingleItem().ShouldBe(Paint.Solid(new Colour(28, 28, 28)));
        sink.Pages[0].Strokes.ShouldHaveSingleItem().Paint.ShouldBe(Paint.Solid(new Colour(150, 150, 150)));
    }
}
