using XRay.Office.Core.Geometry;
using XRay.Office.Core.Units;

namespace XRay.Office.Core.Graphics;

/// <summary>One end of a line: what marker it carries and how big.</summary>
/// <param name="Type">
/// <c>a:headEnd/@type</c> or <c>a:tailEnd/@type</c>: <c>triangle</c>, <c>arrow</c>,
/// <c>stealth</c>, <c>diamond</c>, <c>oval</c> or <c>none</c>.
/// </param>
/// <param name="Width">The <c>w</c> attribute: <c>sm</c>, <c>med</c> or <c>lg</c>.</param>
/// <param name="Length">The <c>len</c> attribute, the same three values.</param>
public readonly record struct LineEnd(string? Type, string? Width, string? Length)
{
    /// <summary>
    /// The binary formats' open arrow, whose outline and proportions LibreOffice draws differently
    /// from DrawingML's <c>arrow</c>.
    /// </summary>
    public const string BinaryOpenArrow = "ms-open";
}

/// <summary>
/// An arrowhead given as an outline of its own, the way ODF's <c>draw:marker</c> states one.
/// </summary>
/// <param name="Outline">
/// The marker, its point at the middle of its top edge. Only its proportions count: it is scaled to
/// <paramref name="Width"/>, and its length follows.
/// </param>
/// <param name="Width">How far it reaches across the line.</param>
/// <param name="IsCentred">Whether its middle sits on the line's end rather than its point.</param>
public sealed record LineMarker(GraphicsPath Outline, Length Width, bool IsCentred);

/// <summary>
/// Draws the arrowheads at the ends of a line, and shortens the line to make room for them.
/// </summary>
/// <remarks>
/// <para>
/// An arrowhead is a <em>filled polygon</em>, not a property of a stroke, which is why nothing in
/// the display list has to know about it: what comes out of here is one closed path per end, to be
/// filled with the line's own colour, plus a shortened shaft. LibreOffice does the same thing at
/// the same layer — <c>PolygonStrokeArrowPrimitive2D</c> decomposes into a stroke and up to two
/// filled polygons (<c>drawinglayer/source/primitive2d/polygonprimitive2d.cxx:704-760</c>).
/// </para>
/// <para>
/// In Core, and returning paths rather than any one family's shape record, because a line with an
/// arrow on it is a line with an arrow on it: <c>a:headEnd</c> and <c>a:tailEnd</c> mean the same
/// in a slide and in a Word document, and the corpus has <b>608 of them across 38 docx</b> that
/// were drawn as plain lines because this lived in <c>XRay.Office.Presentations</c>.
/// </para>
/// <para>
/// <strong>The size is a multiple of the line width, floored at 0.7 mm.</strong>
/// <c>lclPushMarkerProperties</c> (<c>oox/source/drawingml/lineproperties.cxx:239-330</c>) takes
/// <c>max(lineWidth, 70)</c> in hundredths of a millimetre and multiplies it by 2, 3 or 5 for a
/// small, medium or large marker — 2.5, 3.5 or 5.5 for the open <c>arrow</c>, which is drawn
/// thinner. So a medium triangle on a three-point line is 9.01 pt across and 9.01 pt long, and on
/// a hairline it is 2.1 pt rather than nothing.
/// </para>
/// <para>
/// <strong>The shaft is shortened by the marker's length less a fifteenth of its width.</strong>
/// That fifteenth is a deliberate overlap — "a compromise between straight and peaked markers",
/// in the comment at <c>polygonprimitive2d.cxx:730</c> — and without it a peaked marker shows a
/// gap between its notch and the line. Measured on <c>slide-shape-features.pptx</c> against 26.2.4.2:
/// a 15.02 pt stealth tail on a line ending at 504 pt left the shaft ending at 489.969, which is
/// 15.024 − 15.024/15 to within six thousandths of a point, and 26.8.4.1 answers the same.
/// Releases 26.8.1 to 26.8.3 stopped a notched marker's shaft at the notch (a0c13790095); that was
/// reverted for 26.8.4 (573985f6972, tdf#174517).
/// </para>
/// </remarks>
public static class LineEnds
{
    /// <summary>
    /// The smallest marker base, in hundredths of a millimetre: 0.7 mm.
    /// </summary>
    /// <remarks>
    /// <c>nBaseLineWidth = max(nLineWidth, 70)</c>. Without the floor a hairline — which is what
    /// LibreOffice's own export writes for a line whose width the file omits — would carry an
    /// arrowhead of no size at all.
    /// </remarks>
    private const long MinimumBaseMm100 = 70;

    /// <summary>
    /// Draws the markers a line's two ends carry and returns the shaft to draw instead of it.
    /// </summary>
    /// <param name="outline">The line, in the space it will be drawn in. Must be one open subpath.</param>
    /// <param name="stroke">The pen the shaft is drawn with; the markers take its paint.</param>
    /// <param name="head">The marker at the start, if any.</param>
    /// <param name="tail">The marker at the end, if any.</param>
    public static (GraphicsPath Shaft, List<GraphicsPath> Markers) Apply(
        GraphicsPath outline, Stroke stroke, LineEnd head, LineEnd tail)
    {
        ArgumentNullException.ThrowIfNull(outline);
        ArgumentNullException.ThrowIfNull(stroke);

        List<GraphicsPath> markers = [];
        if (LinePath.Of(outline) is not { } line) return (outline, markers);

        long baseWidth = Math.Max(
            stroke.Width.Emu, Length.FromMm100(MinimumBaseMm100).Emu);

        double trimStart = End(head, line, fromStart: true, baseWidth, stroke, markers);
        double trimEnd = End(tail, line, fromStart: false, baseWidth, stroke, markers);

        return (line.Between(trimStart, line.Length - trimEnd), markers);
    }

    /// <summary>
    /// Draws two markers a document describes by an outline of its own, which is how ODF states an
    /// arrowhead, and returns the shaft to draw instead of the line.
    /// </summary>
    /// <remarks>
    /// The placing, the docking and the overlap are the ones the named markers get, because they are
    /// one function in LibreOffice too (<c>createAreaGeometryForLineStartEnd</c>,
    /// <c>basegfx/source/polygon/b2dlinegeometry.cxx</c>): the OOXML names are turned into outlines
    /// on import. What differs is that the size is stated outright and is not a multiple of the pen.
    /// </remarks>
    /// <param name="outline">The line, in the space it will be drawn in. Must be one open subpath.</param>
    /// <param name="head">The marker at the start, if any.</param>
    /// <param name="tail">The marker at the end, if any.</param>
    public static (GraphicsPath Shaft, List<GraphicsPath> Markers) ApplyMarkers(
        GraphicsPath outline, LineMarker? head, LineMarker? tail)
    {
        ArgumentNullException.ThrowIfNull(outline);

        List<GraphicsPath> markers = [];
        if (LinePath.Of(outline) is not { } line) return (outline, markers);

        double trimStart = End(head, line, fromStart: true, markers);
        double trimEnd = End(tail, line, fromStart: false, markers);

        return trimStart + trimEnd < line.Length
            ? (line.Between(trimStart, line.Length - trimEnd), markers)
            : (new GraphicsPath(), markers);
    }

    private static double End(
        LineMarker? marker, LinePath line, bool fromStart, List<GraphicsPath> markers)
    {
        if (marker is not { Outline.Commands.Count: > 0 } || marker.Width <= Length.Zero) return 0;

        DocRect box = marker.Outline.Bounds();
        if (box.Width <= Length.Zero || box.Height <= Length.Zero) return 0;

        double scale = (double)marker.Width.Emu / box.Width.Emu;
        double length = box.Height.Emu * scale;
        double docking = marker.IsCentred ? 0.5 : 0.0;
        double reach = length * (1.0 - docking);

        DocPoint tip = line.At(fromStart ? 0 : line.Length);
        DocPoint towards = line.At(fromStart ? reach : line.Length - reach);

        double dx = towards.X.Emu - tip.X.Emu;
        double dy = towards.Y.Emu - tip.Y.Emu;
        double span = Math.Sqrt((dx * dx) + (dy * dy));
        if (span <= 0) return 0;

        (double ax, double ay) = (dx / span, dy / span);

        DocPoint Map(DocPoint point)
        {
            double across = (point.X.Emu - box.X.Emu - (box.Width.Emu / 2.0)) * scale;
            double along = ((point.Y.Emu - box.Y.Emu) * scale) - (docking * length);
            return new DocPoint(
                Length.FromEmu((long)Math.Round(tip.X.Emu + (along * ax) + (across * ay))),
                Length.FromEmu((long)Math.Round(tip.Y.Emu + (along * ay) - (across * ax))));
        }

        GraphicsPath placed = new();
        foreach (PathCommand command in marker.Outline.Commands)
        {
            _ = command.Verb switch
            {
                PathVerb.MoveTo => placed.MoveTo(Map(command.Point)),
                PathVerb.LineTo => placed.LineTo(Map(command.Point)),
                PathVerb.CubicTo => placed.CubicTo(
                    Map(command.Control1), Map(command.Control2), Map(command.Point)),
                _ => placed.Close(),
            };
        }

        markers.Add(placed);
        return Math.Max(0, reach - (marker.Width.Emu / 15.0));
    }

    /// <summary>
    /// Places one end's marker and returns how much of the shaft it consumes.
    /// </summary>
    /// <param name="end">The marker.</param>
    /// <param name="line">The line, whose own end point is where the marker's point goes.</param>
    /// <param name="fromStart">Which of the line's two ends this is.</param>
    /// <param name="baseWidth">The size the marker is a multiple of, in EMUs.</param>
    /// <param name="stroke">The pen, for the open arrow's own width.</param>
    /// <param name="markers">Receives the marker path, when there is one.</param>
    private static double End(
        LineEnd end,
        LinePath line,
        bool fromStart,
        long baseWidth,
        Stroke stroke,
        List<GraphicsPath> markers)
    {
        if (Outline(end.Type) is not { } shape) return 0;

        double width = Size(end.Width, end.Type) * baseWidth;
        double length = Size(end.Length, end.Type) * baseWidth;

        // The open arrow's own stroke thickness, as a percentage of the marker's width — the
        // marker is a stroked outline drawn as a filled polygon, so it has to know how thick it
        // is (lineproperties.cxx:313).
        double halfWidth = Math.Max(100.0 * 0.5 * stroke.Width.Emu / Math.Max(1, width), 1.0);

        bool centred = end.Type is "diamond" or "oval";
        double docking = centred ? 0.5 : 0.0;

        // The marker lies along the chord from the tip to where its back meets the line, not along
        // the line's first segment: `createAreaGeometryForLineStartEnd`
        // (`basegfx/source/polygon/b2dlinegeometry.cxx`), which is what puts one on a curve.
        double reach = length * (1.0 - docking);
        DocPoint tip = line.At(fromStart ? 0 : line.Length);
        DocPoint towards = line.At(fromStart ? reach : line.Length - reach);

        double dx = towards.X.Emu - tip.X.Emu;
        double dy = towards.Y.Emu - tip.Y.Emu;
        double span = Math.Sqrt((dx * dx) + (dy * dy));
        if (span <= 0) return 0;

        // The marker's own axes: y runs from the tip back along the line, x across it.
        double ax = dx / span;
        double ay = dy / span;

        GraphicsPath path = new();
        bool first = true;

        foreach ((double px, double py) in shape(halfWidth))
        {
            // Local (0..100, 0..100), scaled so the marker is `width` across and `length` along,
            // then rotated onto the line and moved to the tip. A centred marker slides back by
            // half its length so that its middle, not its point, sits on the end.
            double across = ((px / 100.0) - 0.5) * width;
            double along = ((py / 100.0) - docking) * length;

            // The across axis is the direction turned anticlockwise in this y-down space, which is
            // what puts the polygon's vertices out in the order LibreOffice writes them: its head
            // triangle runs tip, upper-right, lower-right, and turning the other way reverses the
            // winding — invisible under a non-zero fill and not under an even-odd one.
            DocPoint point = new(
                Length.FromEmu((long)Math.Round(tip.X.Emu + (along * ax) + (across * ay))),
                Length.FromEmu((long)Math.Round(tip.Y.Emu + (along * ay) - (across * ax))));

            if (first)
            {
                path.MoveTo(point);
                first = false;
            }
            else
            {
                path.LineTo(point);
            }
        }

        path.Close();

        markers.Add(path);

        // What the shaft gives up: the marker's length beyond the docking point, less the fifteenth
        // of its width that makes the two overlap. A notched back (`stealth`) is not an exception:
        // upstream a0c13790095 stopped the shaft at the notch in 26.8.1 to 26.8.3 and was reverted
        // for 26.8.4 (573985f6972, tdf#174517).
        return Math.Max(0, (length * (1.0 - docking)) - (width / 15.0));
    }

    /// <summary>How many times the base width a marker is, by <c>sm</c>/<c>med</c>/<c>lg</c>.</summary>
    /// <remarks>
    /// The open arrows are larger at every size, because they are an outline rather than a solid
    /// and would otherwise read as smaller: the DrawingML one by half a step
    /// (<c>lineproperties.cxx:287-298</c>) and the binary one by the numbers of
    /// <c>GetLineArrow</c> (<c>filter/source/msfilter/msdffimp.cxx</c>:825-840).
    /// </remarks>
    private static double Size(string? size, string? type)
    {
        (double small, double medium, double large) = type switch
        {
            "arrow" => (2.5, 3.5, 5.5),
            LineEnd.BinaryOpenArrow => (3.5, 4.5, 6.0),
            _ => (2.0, 3.0, 5.0),
        };

        return size switch { "sm" => small, "lg" => large, _ => medium };
    }

    /// <summary>
    /// The marker outlines, in a hundred-by-hundred space with the point at the top.
    /// </summary>
    /// <remarks>
    /// Transcribed from <c>lclPushMarkerProperties</c>, which builds exactly these five polygons
    /// (<c>oox/source/drawingml/lineproperties.cxx:318-368</c>). The <c>oval</c> is a polygon
    /// there too — twelve points round the ellipse — rather than a curve, so this is the shape
    /// LibreOffice actually fills and not an approximation of it.
    /// </remarks>
    private static Func<double, IEnumerable<(double X, double Y)>>? Outline(string? type)
        => type switch
        {
            "triangle" => _ => [(50, 0), (100, 100), (0, 100)],
            "stealth" => _ => [(50, 0), (100, 100), (50, 60), (0, 100)],
            "diamond" => _ => [(50, 0), (100, 50), (50, 100), (0, 50)],
            "oval" => _ =>
            [
                (50, 0), (75, 7), (93, 25), (100, 50), (93, 75), (75, 93),
                (50, 100), (25, 93), (7, 75), (0, 50), (7, 25), (25, 7),
            ],
            "arrow" => half =>
            [
                (50, 0),
                (100, 100 - (half * 1.5)),
                (100 - (half * 1.5), 100),
                (50 + half, 5.5 * half),
                (50 + half, 100),
                (50 - half, 100),
                (50 - half, 5.5 * half),
                (half * 1.5, 100),
                (0, 100 - (half * 1.5)),
            ],
            LineEnd.BinaryOpenArrow => _ => [(50, 0), (100, 91), (85, 100), (50, 36), (15, 100), (0, 91)],
            _ => null,
        };

    /// <summary>
    /// One open line of straight and curved segments, measured along itself.
    /// </summary>
    /// <remarks>
    /// A single open subpath is all an arrowhead can sit on: every connector preset is one, the
    /// curved ones included, and a closed path or several subpaths are left alone.
    /// </remarks>
    private sealed class LinePath
    {
        /// <summary>
        /// How many chords stand for a curve's length: the error on a connector's quarter turn is a
        /// ten-thousandth of it.
        /// </summary>
        private const int Chords = 32;

        private readonly List<(PathCommand Command, DocPoint From, double Length)> _segments = [];

        /// <summary>The line's length, in EMUs.</summary>
        public double Length { get; private set; }

        public static LinePath? Of(GraphicsPath path)
        {
            LinePath line = new();
            DocPoint? at = null;

            foreach (PathCommand command in path.Commands)
            {
                switch (command.Verb)
                {
                    case PathVerb.MoveTo when at is null:
                        at = command.Point;
                        break;

                    case PathVerb.LineTo or PathVerb.CubicTo when at is { } from:
                        double length = Measure(command, from);

                        // A segment of no length has no direction for a marker to take.
                        if (length > 0)
                        {
                            line._segments.Add((command, from, length));
                            line.Length += length;
                        }

                        at = command.Point;
                        break;

                    default:
                        return null;
                }
            }

            return line._segments.Count > 0 ? line : null;
        }

        /// <summary>The point a distance along the line, clamped to its two ends.</summary>
        public DocPoint At(double distance)
        {
            foreach ((PathCommand command, DocPoint from, double length) in _segments)
            {
                if (distance <= length)
                {
                    return distance <= 0 ? from : Point(command, from, Parameter(command, from, distance));
                }

                distance -= length;
            }

            return _segments[^1].Command.Point;
        }

        /// <summary>The part of the line between two distances along it.</summary>
        /// <remarks>
        /// A line shorter than its markers comes back as a point in the middle of what they left,
        /// which is <c>getSnippetAbsolute</c>'s answer (<c>basegfx/source/polygon/b2dpolygontools.cxx</c>)
        /// and draws nothing, rather than as a line running backwards.
        /// </remarks>
        public GraphicsPath Between(double from, double to)
        {
            GraphicsPath path = new();
            from = Math.Clamp(from, 0, Length);
            to = Math.Clamp(to, 0, Length);

            if (from >= to)
            {
                DocPoint middle = At((from + to) / 2);
                return path.MoveTo(middle).LineTo(middle);
            }

            bool started = false;
            double start = 0;
            foreach ((PathCommand command, DocPoint origin, double length) in _segments)
            {
                double end = start + length;
                if (end > from && start < to)
                {
                    double first = start >= from ? 0 : Parameter(command, origin, from - start);
                    double last = end <= to ? 1 : Parameter(command, origin, to - start);
                    Append(path, command, origin, first, last, ref started);
                }

                start = end;
            }

            return path;
        }

        /// <summary>Appends the part of a segment between two of its parameters.</summary>
        private static void Append(
            GraphicsPath path, PathCommand command, DocPoint from, double first, double last, ref bool started)
        {
            if (!started)
            {
                path.MoveTo(first == 0 ? from : Point(command, from, first));
                started = true;
            }

            if (command.Verb == PathVerb.LineTo)
            {
                path.LineTo(last == 1 ? command.Point : Point(command, from, last));
                return;
            }

            // The curve cut at `last` and then what is left of it at `first`, by de Casteljau.
            (DocPoint a, DocPoint b, DocPoint c, DocPoint d) = (from, command.Control1, command.Control2, command.Point);
            if (last < 1)
            {
                DocPoint ab = Mix(a, b, last), bc = Mix(b, c, last), cd = Mix(c, d, last);
                DocPoint abc = Mix(ab, bc, last);
                (b, c, d) = (ab, abc, Mix(abc, Mix(bc, cd, last), last));
            }

            if (first > 0)
            {
                double at = first / last;
                DocPoint ab = Mix(a, b, at), bc = Mix(b, c, at), cd = Mix(c, d, at);
                DocPoint bcd = Mix(bc, cd, at);
                (b, c) = (bcd, cd);
            }

            path.CubicTo(b, c, d);
        }

        private static double Measure(PathCommand command, DocPoint from)
        {
            if (command.Verb == PathVerb.LineTo) return Distance(from, command.Point);

            double length = 0;
            DocPoint last = from;
            for (int i = 1; i <= Chords; i++)
            {
                DocPoint next = Point(command, from, i / (double)Chords);
                length += Distance(last, next);
                last = next;
            }

            return length;
        }

        /// <summary>The curve parameter a distance along a segment is at.</summary>
        private static double Parameter(PathCommand command, DocPoint from, double distance)
        {
            if (command.Verb == PathVerb.LineTo) return distance / Distance(from, command.Point);

            DocPoint last = from;
            for (int i = 1; i <= Chords; i++)
            {
                DocPoint next = Point(command, from, i / (double)Chords);
                double chord = Distance(last, next);
                if (chord > 0 && distance <= chord) return (i - 1 + (distance / chord)) / Chords;

                distance -= chord;
                last = next;
            }

            return 1;
        }

        private static DocPoint Point(PathCommand command, DocPoint from, double t)
        {
            if (command.Verb == PathVerb.LineTo) return Mix(from, command.Point, t);

            DocPoint ab = Mix(from, command.Control1, t);
            DocPoint bc = Mix(command.Control1, command.Control2, t);
            DocPoint cd = Mix(command.Control2, command.Point, t);
            return Mix(Mix(ab, bc, t), Mix(bc, cd, t), t);
        }

        private static DocPoint Mix(DocPoint a, DocPoint b, double t) => new(
            Units.Length.FromEmu((long)Math.Round(a.X.Emu + ((b.X.Emu - a.X.Emu) * t))),
            Units.Length.FromEmu((long)Math.Round(a.Y.Emu + ((b.Y.Emu - a.Y.Emu) * t))));

        private static double Distance(DocPoint a, DocPoint b)
        {
            double dx = b.X.Emu - a.X.Emu;
            double dy = b.Y.Emu - a.Y.Emu;
            return Math.Sqrt((dx * dx) + (dy * dy));
        }
    }
}
