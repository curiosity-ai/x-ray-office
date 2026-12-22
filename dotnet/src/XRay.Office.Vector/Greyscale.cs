using XRay.Office.Core.Graphics;

namespace XRay.Office.Vector;

/// <summary>A recorded drawing with its colours reduced to their luminance.</summary>
internal static class Greyscale
{
    /// <summary>The pair that maps a picture's pixels onto the ramp from black to white.</summary>
    private static readonly DuotoneRecolour Pixels = new(Colour.Black, Colour.White);

    /// <summary>The same commands, in grey.</summary>
    public static DisplayList Of(DisplayList content)
    {
        DisplayList grey = new();

        foreach (DrawingCommand command in content.Commands)
        {
            DrawingCommand recoloured = command switch
            {
                FillCommand fill => fill with { Paint = Of(fill.Paint) },
                StrokeCommand line => line with { Stroke = line.Stroke with { Paint = Of(line.Stroke.Paint) } },
                GlyphRunCommand glyphs => glyphs with { Paint = Of(glyphs.Paint) },
                ImageCommand picture => picture with { Image = Of(picture.Image) },
                _ => command,
            };

            recoloured.ApplyTo(grey);
        }

        return grey;
    }

    private static Paint Of(Paint paint) => paint switch
    {
        SolidPaint solid => new SolidPaint(Of(solid.Colour)),
        GradientPaint gradient => gradient with
        {
            Stops = [.. gradient.Stops.Select(stop => stop with { Colour = Of(stop.Colour) })],
        },
        BitmapPaint bitmap => bitmap with { Image = Of(bitmap.Image) },
        MeshPaint mesh => mesh with
        {
            Vertices = [.. mesh.Vertices.Select(vertex => vertex with { Colour = Of(vertex.Colour) })],
        },
        HatchPaint hatch => hatch with
        {
            LineColour = Of(hatch.LineColour),
            Background = hatch.Background is { } background ? Of(background) : null,
        },
        _ => paint,
    };

    // A duotone the picture already has is a ramp of its own, whose ends turn grey.
    private static RasterImage Of(RasterImage image) => image with
    {
        Duotone = image.Duotone is { } ramp ? new DuotoneRecolour(Of(ramp.Dark), Of(ramp.Light)) : Pixels,
    };

    private static Colour Of(Colour colour)
    {
        byte grey = (byte)(((colour.B * 29) + (colour.G * 151) + (colour.R * 76)) >> 8);
        return new Colour(grey, grey, grey, colour.A);
    }
}
