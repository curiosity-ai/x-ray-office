using System.Xml.Linq;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.TestKit;
using XRay.Office.WordProcessing.Layout;
using XRay.Office.WordProcessing.Ooxml;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>The drop shadow of a shape and of a picture, which was read by slides only (words-16).</summary>
public sealed class FrameShadowTests
{
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private const string Effects = """
        <a:effectLst><a:outerShdw dist="127000" dir="0"><a:srgbClr val="808080"><a:alpha val="40000"/></a:srgbClr>
        </a:outerShdw></a:effectLst>
        """;

    [Fact]
    public void AShapesShadowFallsWhereItIsStated()
    {
        FrameShadow shadow = Read("wps", Effects).Shadow.ShouldNotBeNull();

        shadow.Offset.X.Points.ShouldBe(10, 0.01);
        shadow.Offset.Y.Points.ShouldBe(0, 0.01);
        shadow.Colour.ShouldBe(Colour.FromRgb(0x808080));
        shadow.Opacity.ShouldBe(0.4, 0.01);

        Read("wps", "").Shadow.ShouldBeNull();
    }

    /// <summary>A Writer graphic's shadow goes as far across as down, by the mean of the two.</summary>
    [Fact]
    public void APicturesGoesAsFarAcrossAsDown()
    {
        FrameShadow shadow = Read("pic", Effects).Shadow.ShouldNotBeNull();

        shadow.Offset.X.Points.ShouldBe(5, 0.01);
        Math.Abs(shadow.Offset.Y.Points).ShouldBe(5, 0.01);
    }

    /// <summary>It is drawn under the shape, moved by the offset.</summary>
    [Fact]
    public void ItIsDrawnBeforeTheShape()
    {
        DocSize size = new(Length.FromPoints(100), Length.FromPoints(50));
        PlacedFrame placed = new(
            new PageFrame
            {
                Size = size,
                Fill = Colour.Black,
                Shadow = new FrameShadow(
                    new DocPoint(Length.FromPoints(7), Length.FromPoints(3)), Colour.FromRgb(0x808080), 1),
            },
            new DocRect(Length.Zero, Length.Zero, size.Width, size.Height));

        RecordingDrawingSink sink = new();
        sink.BeginPage(size);
        PageDrawing.Draw(MiniDocx.Layout("<w:p/>").Pages[0] with { Frames = [placed] }, [], sink);
        sink.EndPage();

        List<Paint> fills = sink.Pages[0].Fills;
        fills.Count.ShouldBe(2);
        fills[0].ShouldBe(Paint.Solid(Colour.FromRgb(0x808080)));
        fills[1].ShouldBe(Paint.Solid(Colour.Black));
    }

    private static PageFrame Read(string kind, string effects)
    {
        string uri = kind == "pic"
            ? "http://schemas.openxmlformats.org/drawingml/2006/picture"
            : "http://schemas.microsoft.com/office/word/2010/wordprocessingShape";
        string tag = kind == "pic" ? "pic:pic" : "wps:wsp";
        return DocxFrames.ReadAll(
            XElement.Parse(
                $"""
                <w:drawing xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main" xmlns:a="{A}"
                  xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing" xmlns:{kind}="{uri}">
                  <wp:anchor><wp:extent cx="914400" cy="914400"/><wp:wrapNone/><a:graphic><a:graphicData>
                    <{tag}><{kind}:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="914400" cy="914400"/></a:xfrm>
                      <a:prstGeom prst="rect"/>{effects}</{kind}:spPr></{tag}>
                  </a:graphicData></a:graphic></wp:anchor></w:drawing>
                """),
            _ => [], anchorOffset: 0, pictures: null)[0];
    }
}
