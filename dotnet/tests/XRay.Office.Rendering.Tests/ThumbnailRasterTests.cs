using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.Rendering.Raster;
using Shouldly;
using SkiaSharp;

namespace XRay.Office.Rendering.Tests;

/// <summary>What becomes of a page's detail when it is drawn at a few pixels to the inch.</summary>
public sealed class ThumbnailRasterTests
{
    /// <summary>A hundred points square at <paramref name="dpi"/>.</summary>
    private static SKBitmap Rasterise(double dpi, Action<IDrawingSink> draw)
        => new RasterRenderer(new RasterRenderOptions { Dpi = dpi })
            .Rasterise(new DrawnPage(new DocSize(Length.FromPoints(100), Length.FromPoints(100)), draw));

    private static DocRect Square(double at, double size) => new(
        Length.FromPoints(at), Length.FromPoints(at), Length.FromPoints(size), Length.FromPoints(size));

    /// <summary>
    /// Mostly black with every eighth column white: a picture whose average is an eighth grey and
    /// none of whose pixels is.
    /// </summary>
    private static RasterImage Comb(int size)
    {
        byte[] pixels = new byte[size * size * 4];
        for (int i = 0; i < size * size; i++)
        {
            pixels.AsSpan(i * 4, 3).Fill((byte)(i % size % 8 == 0 ? 255 : 0));
            pixels[(i * 4) + 3] = 255;
        }

        return new RasterImage { Width = size, Height = size, Pixels = pixels };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AShrunkenPictureIsAveraged(bool asFill)
    {
        // 1024 pixels in 80: twelve and more to one.
        RasterImage comb = Comb(1024);
        using SKBitmap page = Rasterise(72, sink =>
        {
            if (asFill)
            {
                sink.FillPath(
                    GraphicsPath.Rectangle(Square(10, 80)),
                    new BitmapPaint(comb, DocSize.Empty, default, Stretch: true));
            }
            else
            {
                sink.DrawImage(comb, Square(10, 80));
            }
        });

        for (int x = 14; x < 86; x++) ((int)page.GetPixel(x, 50).Red).ShouldBeInRange(12, 60, $"column {x}");
    }

    [Fact]
    public void AShrunkenPictureIsAveragedUnderATransformToo()
    {
        RasterImage comb = Comb(256);
        using SKBitmap page = Rasterise(72, sink =>
        {
            // Placed at its own size and shrunk by the page, as a metafile's or a group's picture is.
            sink.Transform(new AffineTransform(0.1, 0, 0, 0.1, 0, 0));
            sink.DrawImage(comb, Square(0, 256));
        });

        for (int x = 2; x < 23; x++) ((int)page.GetPixel(x, 10).Red).ShouldBeInRange(12, 60, $"column {x}");
    }

    /// <summary>A pattern a few pixels a side stays made of blocks when it is enlarged.</summary>
    [Fact]
    public void AnEnlargedTileKeepsItsBlocks()
    {
        using SKBitmap page = Rasterise(72, sink => sink.FillPath(
            GraphicsPath.Rectangle(Square(0, 80)),
            new BitmapPaint(Comb(8), new DocSize(Length.FromPoints(80), Length.FromPoints(80)), default, Stretch: false)));

        ((int)page.GetPixel(8, 40).Red).ShouldBe(255);
        ((int)page.GetPixel(11, 40).Red).ShouldBe(0);
    }

    [Fact]
    public void APictureAtItsOwnSizeKeepsItsPixels()
    {
        RasterImage comb = Comb(80);
        using SKBitmap page = Rasterise(72, sink => sink.DrawImage(comb, Square(10, 80)));

        ((int)page.GetPixel(18, 50).Red).ShouldBe(255);
        ((int)page.GetPixel(19, 50).Red).ShouldBe(0);
    }

    /// <summary>A table's grid of half-point lines, and one of a twentieth, are both still there.</summary>
    [Theory]
    [InlineData(0.05, 1)]
    [InlineData(0.5, 1)]
    [InlineData(0.5, 0.25)]
    public void AThinLineIsAtLeastAPixelWide(double width, double scale)
    {
        using SKBitmap page = Rasterise(18, sink =>
        {
            sink.Transform(new AffineTransform(scale, 0, 0, scale, 0, 0));
            sink.StrokePath(
                new GraphicsPath()
                    .MoveTo(new DocPoint(Length.Zero, Length.FromPoints(50 / scale)))
                    .LineTo(new DocPoint(Length.FromPoints(100 / scale), Length.FromPoints(50 / scale))),
                new Stroke(Paint.Solid(Colour.Black), Length.FromPoints(width)));
        });

        // A pixel of ink down any column, however antialiasing shares it out.
        int ink = Enumerable.Range(0, page.Height).Sum(y => 255 - page.GetPixel(12, y).Red);
        ink.ShouldBeInRange(240, 270);
    }

    [Fact]
    public void ALineOfMoreThanAPixelKeepsItsWidth()
    {
        using SKBitmap page = Rasterise(72, sink => sink.StrokePath(
            new GraphicsPath()
                .MoveTo(new DocPoint(Length.Zero, Length.FromPoints(50)))
                .LineTo(new DocPoint(Length.FromPoints(100), Length.FromPoints(50))),
            new Stroke(Paint.Solid(Colour.Black), Length.FromPoints(3))));

        Enumerable.Range(0, page.Height).Sum(y => 255 - page.GetPixel(12, y).Red).ShouldBeInRange(755, 775);
    }
}
