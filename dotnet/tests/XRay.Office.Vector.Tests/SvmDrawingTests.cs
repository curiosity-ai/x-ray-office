using System.Text;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using Shouldly;

namespace XRay.Office.Vector.Tests;

/// <summary>
/// StarView metafiles, the only picture an old OpenDocument file has of a formula or a chart (misc-05).
/// </summary>
public sealed class SvmDrawingTests
{
    [Fact]
    public void TheHeaderIsThePicturesSize()
    {
        VectorImage image = VectorImages.Decode(Metafile((2540, 1270)));

        image.ViewBox.Width.Points.ShouldBe(72, 0.01);
        image.ViewBox.Height.Points.ShouldBe(36, 0.01);
    }

    /// <summary>A word stands where it is put, in the font and the colour in force.</summary>
    [Fact]
    public void AWordIsDrawn()
    {
        VectorImage image = VectorImages.Decode(Metafile(
            (2540, 2540), Font("Times New Roman", 423), Action(134, 1, Int(0xFF0000)), Action(136, 1, Short(1)),
            Text(1270, 635, "E")));

        GlyphRunCommand run = image.Content.Commands.OfType<GlyphRunCommand>().ShouldHaveSingleItem();
        run.Run.Text.ShouldBe("E");
        run.Run.Origin.X.Points.ShouldBe(36, 0.01);
        run.Run.Origin.Y.Points.ShouldBe(18, 0.01);
        run.Run.FontSize.Points.ShouldBe(12, 0.02);
        run.Paint.ShouldBe(Paint.Solid(Colour.FromRgb(0xFF0000)));
    }

    /// <summary>
    /// After a font whose encoding is UTF-16 the first copy of a text is UTF-16 too, with a longer length:
    /// OpenSymbol's, so every operator of a formula's picture.
    /// </summary>
    [Fact]
    public void AWordInAUnicodeFontIsDrawn()
    {
        VectorImage image = VectorImages.Decode(Metafile(
            (2540, 2540), Font("Liberation Sans", 423, encoding: 0xFFFF),
            Action(
                114, 2, Int(1270), Int(635), Int(1), Encoding.Unicode.GetBytes("="), Int(300), Short(0), Short(1),
                Short(1), Encoding.Unicode.GetBytes("=")),
            Font("Liberation Sans", 423), Text(0, 635, "E")));

        image.Content.Commands.OfType<GlyphRunCommand>().Select(run => run.Run.Text).ShouldBe(["=", "E"]);
    }

    /// <summary>A font of a stated width draws its glyphs as wide as the text's record says.</summary>
    [Fact]
    public void AFontOfItsOwnWidthIsStretched()
    {
        byte[] stretched = Action(
            114, 2, Int(0), Int(635), Bytes("E"), Int(100), Short(0), Short(1), Short(1), Encoding.Unicode.GetBytes("E"));
        VectorImage image = VectorImages.Decode(Metafile(
            (2540, 2540), Font("Liberation Sans", 423, width: 80), stretched, Font("Liberation Sans", 423), stretched));

        List<GlyphRun> runs = [.. image.Content.Commands.OfType<GlyphRunCommand>().Select(command => command.Run)];
        runs.Count.ShouldBe(2);
        runs[0].WidthScale.ShouldBe(100 / (423 * 0.667), 0.01);
        runs[1].WidthScale.ShouldBe(1);
    }

    /// <summary>What is pushed comes back, and only what the push names.</summary>
    [Fact]
    public void APushKeepsWhatItNames()
    {
        const int Fill = 0x0002;
        VectorImage image = VectorImages.Decode(Metafile(
            (1000, 1000), Action(132, 1, Int(0), [0]),
            Action(133, 1, Int(0x00FF00), [1]), Action(139, 1, Short(Fill)), Action(133, 1, Int(0x0000FF), [1]),
            Rectangle(0, 0, 100, 100), Action(140, 1), Rectangle(0, 0, 100, 100)));

        image.Content.Commands.OfType<FillCommand>().Select(fill => fill.Paint)
            .ShouldBe([Paint.Solid(Colour.FromRgb(0x0000FF)), Paint.Solid(Colour.FromRgb(0x00FF00))]);
        image.Content.Commands.OfType<StrokeCommand>().ShouldBeEmpty("the line's colour is switched off");
    }

    /// <summary>The coordinates are moved by the map's origin and scaled by it.</summary>
    [Fact]
    public void ANestedMapScalesTheOneInForce()
    {
        byte[] relative = Action(137, 1, Map(13, 100, 0, (2, 1)));
        VectorImage image = VectorImages.Decode(Metafile((10000, 10000), relative, Rectangle(0, 0, 50, 50)));

        DocRect box = Bounds(image.Content.Commands.OfType<FillCommand>().Single().Path);
        box.X.ShouldBe(Length.FromMm100(200));
        box.Width.ShouldBe(Length.FromMm100(100));
    }

    /// <summary>A record cut anywhere, or with a count that lies, gives what came before it and no more.</summary>
    [Fact]
    public void ADamagedOneIsNotAnError()
    {
        byte[] whole = Metafile(
            (2540, 2540), Font("Arial", 400), Text(0, 0, "word"),
            Action(110, 2, Short(3), Int(0), Int(0), Int(100), Int(0), Int(0), Int(100), [0]),
            Action(113, 2, Int(0), Int(0), Short(0), Short(0), Short(1), Int(int.MaxValue), Short(0)),
            Action(111, 2, Short(0xFFFF)));

        for (int length = 0; length < whole.Length; length++)
            Should.NotThrow(() => VectorImages.Decode(whole.AsMemory(0, length)));

        Random random = new(7);
        for (int i = 0; i < 3000; i++)
        {
            byte[] changed = (byte[])whole.Clone();
            for (int j = 0; j < 4; j++) changed[random.Next(6, changed.Length)] = (byte)random.Next(256);
            Should.NotThrow(() => VectorImages.Decode(changed));
        }
    }

    private static DocRect Bounds(GraphicsPath path)
    {
        List<DocPoint> points = [.. path.Commands.Where(c => c.Verb != PathVerb.Close).Select(c => c.Point)];
        Length left = points.Min(p => p.X), top = points.Min(p => p.Y);
        return new DocRect(left, top, points.Max(p => p.X) - left, points.Max(p => p.Y) - top);
    }

    private static byte[] Metafile((int Width, int Height) size, params byte[][] actions)
        => [.. "VCLMTF"u8,
            .. Record(1, Int(0), Map(0, 0, 0, null), Int(size.Width), Int(size.Height), Int(actions.Length)),
            .. actions.SelectMany(action => action)];

    private static byte[] Map(int unit, int x, int y, (int Over, int Under)? scale)
    {
        (int over, int under) = scale ?? (1, 1);
        return Record(
            1, Short(unit), Int(x), Int(y), Int(over), Int(under), Int(over), Int(under), [(byte)(scale is null ? 1 : 0)]);
    }

    private static byte[] Font(string family, int height, int encoding = 1, int width = 0)
        => Action(138, 1, Record(
            1, Bytes(family), Short(0), Int(width), Int(height), Short(encoding), Short(0), Short(0), Short(5), Short(0),
            Short(0), Short(0), Short(0), Short(0), Short(0), [0, 0, 0, 0]));

    private static byte[] Text(int x, int y, string text)
        => Action(
            112, 2, Int(x), Int(y), Bytes(text), Short(0), Short(0xFFFF), Short(text.Length),
            Encoding.Unicode.GetBytes(text));

    private static byte[] Rectangle(int left, int top, int right, int bottom)
        => Action(103, 1, Int(left), Int(top), Int(right), Int(bottom));

    private static byte[] Action(int type, int version, params byte[][] content)
        => [.. Short(type), .. Record(version, content)];

    private static byte[] Record(int version, params byte[][] content)
        => [.. Short(version), .. Int(content.Sum(part => part.Length)), .. content.SelectMany(part => part)];

    private static byte[] Bytes(string text) => [.. Short(text.Length), .. Encoding.Latin1.GetBytes(text)];

    private static byte[] Short(int value) => BitConverter.GetBytes((ushort)value);

    private static byte[] Int(int value) => BitConverter.GetBytes(value);
}
