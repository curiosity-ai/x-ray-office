using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;

namespace XRay.Office.Spreadsheets.Layout;

/// <summary>What a sparkline draws its values as.</summary>
internal enum SheetSparklineKind
{
    /// <summary>One line through the values.</summary>
    Line,

    /// <summary>A column per value, as tall as the value.</summary>
    Column,

    /// <summary>A column per value, up for a gain and down for a loss, all of one height.</summary>
    WinLoss,
}

/// <summary>What the sparklines of one group have in common.</summary>
internal sealed record SheetSparklineStyle
{
    public SheetSparklineKind Kind { get; init; }

    /// <summary>The weight of the line, in points.</summary>
    public Length LineWeight { get; init; } = Length.FromPoints(0.75);

    public Colour Series { get; init; }

    /// <summary>The colour of the zero line, or null when it is not drawn.</summary>
    public Colour? Axis { get; init; }

    /// <summary>The colour of every point's marker, or null for none. Lines only.</summary>
    public Colour? Markers { get; init; }

    /// <summary>The colours that pick a point out, each null when the group does not ask for it.</summary>
    public Colour? First { get; init; }

    public Colour? Last { get; init; }

    public Colour? High { get; init; }

    public Colour? Low { get; init; }

    public Colour? Negative { get; init; }
}

/// <summary>One sparkline: a small chart drawn in a cell.</summary>
/// <param name="Style">How its group is drawn.</param>
/// <param name="Values">The values in drawing order, null where nothing is drawn.</param>
/// <param name="Minimum">The value at the bottom.</param>
/// <param name="Maximum">The value at the top.</param>
internal sealed record SheetSparkline(
    SheetSparklineStyle Style, IReadOnlyList<double?> Values, double Minimum, double Maximum)
{
    /// <summary>The space left free at each edge, 6 pixels of a 96 dpi screen.</summary>
    /// <remarks>
    /// The geometry is <c>sc::SparklineRenderer</c>'s (<c>sc/source/ui/inc/SparklineRenderer.hxx</c>),
    /// taken at the size it has on a screen. Its lengths are device pixels, so on the PDF writer's fine
    /// device LibreOffice draws the lines and markers as hairlines and Excel does not.
    /// </remarks>
    private static readonly Length Border = Length.FromPoints(4.5);

    /// <summary>Half the side of a marker, 2 such pixels.</summary>
    private static readonly Length HalfMarker = Length.FromPoints(1.5);

    private static readonly Length AxisWeight = Length.FromPoints(0.25);

    /// <summary>Draws the sparkline.</summary>
    /// <param name="cell">The cell's box, or its merged block's.</param>
    /// <param name="scale">The sheet's print scale.</param>
    /// <param name="sink">Receives the drawing commands.</param>
    public void Draw(DocRect cell, double scale, IDrawingSink sink)
    {
        if (Values.Count == 0) return;

        Length across = Length.Min(Border * scale, cell.Width / 4);
        Length down = Length.Min(Border * scale, cell.Height / 4);
        DocRect box = new(
            cell.X + across, cell.Y + down, cell.Width - (across * 2), cell.Height - (down * 2));
        if (box.Width <= Length.Zero || box.Height <= Length.Zero) return;

        sink.Save();
        sink.ClipPath(Rectangle(cell));

        int first = -1;
        int last = -1;
        double low = double.MaxValue;
        double high = double.MinValue;
        for (int at = 0; at < Values.Count; at++)
        {
            if (Values[at] is not { } value) continue;
            if (first < 0) first = at;
            last = at;
            low = Math.Min(low, value);
            high = Math.Max(high, value);
        }

        Colour? Picked(int at, double value)
            => at == first && Style.First is { } opening ? opening
                : at == last && Style.Last is { } closing ? closing
                : value == high && Style.High is { } highest ? highest
                : value == low && Style.Low is { } lowest ? lowest
                : value < 0 && Style.Negative is { } negative ? negative
                : null;

        if (first >= 0)
        {
            if (Style.Kind == SheetSparklineKind.Line) DrawLine(box, scale, sink, Picked);
            else DrawColumns(box, scale, sink, Picked);
        }

        sink.Restore();
    }

    private void DrawLine(
        DocRect box, double scale, IDrawingSink sink, Func<int, double, Colour?> picked)
    {
        DrawAxis(box, scale, sink);

        GraphicsPath path = new();
        List<(DocPoint At, Colour Colour)> markers = [];
        bool joined = false;
        bool any = false;

        for (int at = 0; at < Values.Count; at++)
        {
            if (Values[at] is not { } value)
            {
                joined = false;
                continue;
            }

            double along = Values.Count == 1 ? 0.5 : at / (double)(Values.Count - 1);
            DocPoint point = new(box.X + (box.Width * along), box.Bottom - (box.Height * Share(value)));
            if (joined) path.LineTo(point);
            else path.MoveTo(point);
            any |= joined;
            joined = true;

            if ((picked(at, value) ?? Style.Markers) is { } colour) markers.Add((point, colour));
        }

        if (any)
        {
            sink.StrokePath(
                path, new Stroke(Paint.Solid(Style.Series), Style.LineWeight * scale, LineCap.Butt, LineJoin.Round));
        }

        Length half = HalfMarker * scale;
        foreach ((DocPoint at, Colour colour) in markers)
        {
            sink.FillPath(
                Rectangle(new DocRect(at.X - half, at.Y - half, half * 2, half * 2)), Paint.Solid(colour));
        }
    }

    private void DrawColumns(
        DocRect box, double scale, IDrawingSink sink, Func<int, double, Colour?> picked)
    {
        DrawAxis(box, scale, sink);

        // Columns stand on zero where the scale holds it, and on its nearer end where it does not.
        Length zero = box.Bottom - (box.Height * Math.Clamp(Share(0), 0, 1));
        Length slot = box.Width / Values.Count;

        for (int at = 0; at < Values.Count; at++)
        {
            if (Values[at] is not { } value || value == 0) continue;

            Length end = box.Bottom - (box.Height * Math.Clamp(Share(value), 0, 1));
            Length top = Length.Min(zero, end);
            Length height = Length.Max(zero, end) - top;
            if (height <= Length.Zero) continue;

            sink.FillPath(
                Rectangle(new DocRect(box.X + (slot * at), top, slot * 0.7, height)),
                Paint.Solid(picked(at, value) ?? Style.Series));
        }
    }

    private void DrawAxis(DocRect box, double scale, IDrawingSink sink)
    {
        if (Style.Axis is not { } colour || Minimum > 0 || Maximum < 0) return;

        Length y = box.Bottom - (box.Height * Share(0));
        sink.StrokePath(
            new GraphicsPath().MoveTo(new DocPoint(box.X, y)).LineTo(new DocPoint(box.Right, y)),
            new Stroke(Paint.Solid(colour), AxisWeight * scale));
    }

    /// <summary>How far up the scale a value stands, from 0 to 1 for one inside it.</summary>
    private double Share(double value)
    {
        // Win and loss have one height each, whatever the values are.
        if (Style.Kind == SheetSparklineKind.WinLoss) return (Math.Sign(value) + 1) / 2.0;

        double span = Maximum - Minimum;
        if (!(span > 0) || !double.IsFinite(span))
            return Style.Kind == SheetSparklineKind.Line ? 0.5 : value > 0 ? 1 : 0;

        return Math.Clamp((value - Minimum) / span, -10, 10);
    }

    private static GraphicsPath Rectangle(DocRect area)
        => new GraphicsPath()
            .MoveTo(new DocPoint(area.X, area.Y))
            .LineTo(new DocPoint(area.Right, area.Y))
            .LineTo(new DocPoint(area.Right, area.Bottom))
            .LineTo(new DocPoint(area.X, area.Bottom))
            .Close();
}
