using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.Presentations.Layout;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>WordArt is stroked with the pen its first run states, as LibreOffice 26.8.4.1 does.</summary>
public class SlideWordArtOutlineTests
{
    private const string Pen = "<a:ln w=\"12700\"><a:solidFill><a:srgbClr val=\"0000FF\"/></a:solidFill></a:ln>";
    private const string Yellow = "<a:solidFill><a:srgbClr val=\"FFFF00\"/></a:solidFill>";

    private static PlacedShape WordArt(string line, string before = "")
        => SyntheticSlide.LayOut(SyntheticSlide.Shape(
            SyntheticSlide.Transform(20, 20, 300, 80),
            // The shape's own line is not the text's.
            "<a:ln w=\"50800\"><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></a:ln>",
            "<p:txBody><a:bodyPr><a:prstTxWarp prst=\"textPlain\"><a:avLst/></a:prstTxWarp></a:bodyPr><a:lstStyle/>"
            + $"<a:p>{before}<a:r><a:rPr sz=\"4000\">{line}{Yellow}<a:latin typeface=\"Liberation Sans\"/></a:rPr>"
            + "<a:t>Word</a:t></a:r></a:p></p:txBody>")).Shapes.ShouldHaveSingleItem();

    [Theory]
    [InlineData("")]
    // A leading break has a run and no characters, so it is not the one that decides.
    [InlineData("<a:br><a:rPr sz=\"1000\"/></a:br>")]
    public void TheRunsPenOutlinesTheCurves(string before)
    {
        PlacedShape shape = WordArt(Pen, before);

        shape.Fill.ShouldBe(Paint.Solid(Colour.FromRgb(0xFFFF00)));
        Stroke line = shape.Line.ShouldNotBeNull();
        line.Paint.ShouldBe(Paint.Solid(Colour.FromRgb(0x0000FF)));
        line.Width.Points.ShouldBe(1, 0.02);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<a:ln w=\"12700\"><a:noFill/></a:ln>")]
    public void WithoutOneThereIsNoOutline(string line) => WordArt(line).Line.ShouldBeNull();
}
