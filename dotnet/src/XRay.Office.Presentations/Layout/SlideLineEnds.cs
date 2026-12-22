using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;

namespace XRay.Office.Presentations.Layout;

/// <summary>Puts a shape on the page with the arrowheads its line carries.</summary>
internal static class SlideLineEnds
{
    /// <summary>
    /// Adds a shape, and the arrowheads its line carries.
    /// </summary>
    /// <remarks>
    /// After the shape rather than before, because a marker is filled over the end of the shaft
    /// and the overlap between them is deliberate — a fifteenth of the marker's width, so that a
    /// notched arrowhead has no gap behind it. Drawing the markers first would put the shaft's
    /// own cap on top of that overlap.
    /// </remarks>
    public static void Add(PlacedShape shape, List<PlacedShape> shapes)
    {
        if (shape.Line is not { } stroke
            || (shape.HeadEnd.Type is null && shape.TailEnd.Type is null))
        {
            shapes.Add(shape);
            return;
        }

        (GraphicsPath shaft, List<GraphicsPath> markers) =
            LineEnds.Apply(shape.Outline, stroke, shape.HeadEnd, shape.TailEnd);

        // Whichever of the two painted paths *was* the whole outline follows it onto the shaft; a
        // subpath split that made one of them a proper part of the outline is left alone, because
        // shortening a shaft says nothing about which of a preset's subpaths are painted.
        shapes.Add(shape with
        {
            Outline = shaft,
            FillOutline =
                ReferenceEquals(shape.FillOutline, shape.Outline) ? shaft : shape.FillOutline,
            StrokeOutline =
                ReferenceEquals(shape.StrokeOutline, shape.Outline) ? shaft : shape.StrokeOutline,
        });

        // A marker is a filled polygon beside the shaft, so it becomes a shape of its own — with
        // the line's name, the line's paint, and no line of its own.
        foreach (GraphicsPath marker in markers)
        {
            shapes.Add(new PlacedShape
            {
                Name = shape.Name,
                Outline = marker,
                Bounds = DocRect.Empty,
                Fill = stroke.Paint,
            });
        }
    }
}
