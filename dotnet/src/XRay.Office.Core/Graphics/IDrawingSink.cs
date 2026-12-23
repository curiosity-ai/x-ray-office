using XRay.Office.Core.Geometry;
using XRay.Office.Core.Units;

namespace XRay.Office.Core.Graphics;

/// <summary>
/// The device-independent drawing interface every rendering backend implements and
/// every laid-out page draws into.
/// </summary>
/// <remarks>
/// <para>
/// This is the seam that keeps format parsing separate from rasterisation. Layout
/// code emits drawing commands; backends in <c>XRay.Office.Rendering</c> turn them into
/// pixels, PDF operators or SVG elements. Neither side knows about the other.
/// </para>
/// <para>
/// It is closely modelled on LibreOffice's <c>GDIMetaFile</c> / <c>MetaAction</c>
/// display list (<c>include/vcl/metaact.hxx</c>) and its <c>drawinglayer</c>
/// primitives, for a specific reason: those are the two places LibreOffice itself
/// funnels all output through, so anything expressible in a Writer, Calc or Impress
/// document is expressible here. Where the two differ, we follow
/// <c>drawinglayer</c>'s retained-primitive style rather than the older imperative
/// metafile style, since it composes better.
/// </para>
/// <para>
/// Design constraints worth preserving:
/// </para>
/// <list type="bullet">
///   <item><description>
///     <b>Resolution independence.</b> Every coordinate is a <see cref="Length"/> in
///     EMUs. Backends decide device resolution; layout never sees pixels. This is what
///     lets one layout drive both a 96 DPI thumbnail and a print-resolution PDF.
///   </description></item>
///   <item><description>
///     <b>Text stays text.</b> <see cref="DrawGlyphRun"/> carries positioned glyph
///     IDs, not outlines, so a PDF backend can embed real searchable text and a
///     raster backend can hint properly. Converting text to paths early would make
///     both impossible.
///   </description></item>
///   <item><description>
///     <b>Explicit state stack.</b> <see cref="Save"/>/<see cref="Restore"/> scope the
///     clip and transform. There is no ambient style state: every draw call carries
///     its own paint, which keeps command streams reorderable and cacheable.
///   </description></item>
/// </list>
/// </remarks>
public interface IDrawingSink
{
    /// <summary>
    /// Begins a page of the given size. Called once before that page's content.
    /// </summary>
    void BeginPage(DocSize size);

    /// <summary>Ends the current page.</summary>
    void EndPage();

    /// <summary>Pushes the current clip and transform onto the state stack.</summary>
    void Save();

    /// <summary>Pops the state stack, restoring the previous clip and transform.</summary>
    void Restore();

    /// <summary>
    /// Concatenates a transform onto the current one. Affects everything drawn until
    /// the next <see cref="Restore"/>.
    /// </summary>
    void Transform(AffineTransform transform);

    /// <summary>
    /// Intersects the current clip with a path. Office formats need arbitrary-path
    /// clipping, not just rectangles — cropped and rotated pictures are routine.
    /// </summary>
    void ClipPath(GraphicsPath path, FillRule rule = FillRule.NonZero);

    /// <summary>
    /// The same clip, for the case where the text it covers is still part of the document.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ink and the text layer are different things and a clip is allowed to separate them. A
    /// backend that rasterises must treat this exactly as <see cref="ClipPath"/> — the ink is cut
    /// either way — but one that writes text has to keep the glyphs the clip covers, because they
    /// are the document's own words rather than a picture's spare corner.
    /// </para>
    /// <para>
    /// The distinction is measured rather than a matter of taste. A spreadsheet cell whose text
    /// overruns the columns the page prints is cut at the block's edge by LibreOffice's own
    /// output, and <strong>the glyphs stay in its PDF's text layer</strong>: on
    /// <c>Data-Architecture-Tool-Fit-Assessment-Template.xlsx</c> the reference's ink ends at
    /// 241.8 pt, exactly where ours does, while <c>pdftotext</c> reads all 2230 of its words.
    /// Dropping them instead cost 124 words on that document alone. A metafile drawing far
    /// outside the frame it is played into is the opposite case, and is what the plain
    /// <see cref="ClipPath"/> keeps out of the text layer.
    /// </para>
    /// <para>
    /// Defaulted to <see cref="ClipPath"/> so that a backend which draws no text — or which draws
    /// it all — needs to know nothing about the difference.
    /// </para>
    /// </remarks>
    void ClipPathKeepingText(GraphicsPath path, FillRule rule = FillRule.NonZero)
        => ClipPath(path, rule);

    /// <summary>Fills a path.</summary>
    void FillPath(GraphicsPath path, Paint paint, FillRule rule = FillRule.NonZero);

    /// <summary>Strokes a path.</summary>
    void StrokePath(GraphicsPath path, Stroke stroke);

    /// <summary>
    /// Draws a run of positioned glyphs from a single font.
    /// </summary>
    /// <remarks>
    /// Shaping has already happened by this point: the run holds resolved glyph IDs
    /// and their positions. Backends must not re-shape, or they would disagree with
    /// the layout that produced the positions.
    /// </remarks>
    void DrawGlyphRun(GlyphRun run, Paint paint);

    /// <summary>
    /// Draws a raster image into the given destination rectangle.
    /// </summary>
    /// <param name="image">The image to draw.</param>
    /// <param name="destination">Where to place it; the image is scaled to fit.</param>
    /// <param name="opacity">A uniform opacity multiplier from 0 to 1.</param>
    void DrawImage(RasterImage image, DocRect destination, double opacity = 1.0);

    /// <summary>
    /// Renders drawing commands offscreen into a bitmap of its own and hands the pixels back, or
    /// returns null when this sink has no rasteriser.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Not a drawing command: nothing reaches the page. It exists for the effects LibreOffice
    /// computes from a shape's <em>pixels</em> — a soft edge keeps its content's colours under a
    /// processed copy of its alpha, a glow is grown from the alpha of text or of a picture — at a
    /// resolution the document fixes rather than the device: the reference renders the content
    /// into a grid of hundredths of a millimetre capped at 250 000 pixels whatever it is exported
    /// to. So the layout decides the grid and does the arithmetic, which has to be bit-exact and
    /// the same for every backend, and the backend only lends the rasteriser it already has. See
    /// <see cref="ShapeEffects"/>.
    /// </para>
    /// <para>
    /// The commands <paramref name="draw"/> issues are in the same coordinates as the page's, and
    /// <paramref name="area"/> is the part of that space the bitmap covers, its edges the
    /// bitmap's edges; the current transform and clip of this sink do not apply. The bitmap starts
    /// fully transparent and comes back as straight RGBA.
    /// </para>
    /// <para>
    /// Defaulted to null, so a sink that records rather than renders — a test's, a metafile's
    /// display list — needs nothing, and an effect that needs pixels is simply not drawn there.
    /// </para>
    /// </remarks>
    /// <param name="width">The bitmap's width in pixels.</param>
    /// <param name="height">The bitmap's height in pixels.</param>
    /// <param name="area">The rectangle of drawing space the bitmap covers.</param>
    /// <param name="draw">Issues the commands to render, into the sink it is given.</param>
    RasterImage? Rasterise(int width, int height, DocRect area, Action<IDrawingSink> draw) => null;

    /// <summary>
    /// Begins a transparency group: subsequent drawing is composited offscreen and
    /// then blended in one step at the given opacity.
    /// </summary>
    /// <remarks>
    /// Required for correctness, not just efficiency. A group drawn at 50% opacity
    /// looks different from each of its members drawn at 50%, and office formats
    /// apply group-level transparency to shape groups.
    /// </remarks>
    void BeginTransparencyGroup(double opacity);

    /// <summary>Ends the innermost transparency group and composites it.</summary>
    void EndTransparencyGroup();

    /// <summary>
    /// Marks a rectangle on the current page as a link to an external address.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Not a drawing command: nothing is painted, and a sink that has no notion of a link ignores it,
    /// which is the default. A PDF sink writes a <c>/Link</c> annotation with a <c>/URI</c> action, so the
    /// rectangle is clickable in a viewer; a raster sink has nothing to do with it.
    /// </para>
    /// <para>
    /// The rectangle is in the same y-down page space as the drawing commands and is mapped through the
    /// transform in force when it is added.
    /// </para>
    /// </remarks>
    /// <param name="area">The clickable region.</param>
    /// <param name="uri">The address the link opens.</param>
    void AddLink(DocRect area, string uri)
    {
    }

    /// <summary>
    /// Marks a rectangle on the current page as a link to a named place in the same document.
    /// </summary>
    /// <param name="area">The clickable region.</param>
    /// <param name="destination">
    /// A name given to <see cref="AddDestination"/>, on this page or any other. A name that is never
    /// declared is dropped when the file is finished.
    /// </param>
    void AddInternalLink(DocRect area, string destination)
    {
    }

    /// <summary>
    /// Declares a named place on the current page: a bookmark, a cross-reference target.
    /// </summary>
    /// <param name="name">The name, unique within the document; a repeat keeps the first.</param>
    /// <param name="position">The point a link to it should scroll to.</param>
    void AddDestination(string name, DocPoint position)
    {
    }

    /// <summary>
    /// Adds an entry to the document outline (the bookmarks panel of a PDF viewer) pointing at a place on
    /// the current page.
    /// </summary>
    /// <param name="level">
    /// The nesting depth, starting at 1. A jump of more than one level nests under the nearest shallower
    /// entry rather than creating the levels in between.
    /// </param>
    /// <param name="title">The text shown for the entry.</param>
    /// <param name="position">The point the entry scrolls to.</param>
    void AddOutlineEntry(int level, string title, DocPoint position)
    {
    }
}

/// <summary>How to decide which parts of a self-intersecting path are inside it.</summary>
public enum FillRule
{
    /// <summary>The non-zero winding rule. The default in every office format.</summary>
    NonZero = 0,

    /// <summary>The even-odd rule.</summary>
    EvenOdd,
}

/// <summary>
/// A geometric path: a sequence of subpaths made of lines and cubic Beziers.
/// </summary>
/// <remarks>
/// Cubic Beziers alone are enough — quadratics upconvert exactly, and arcs and
/// rounded rectangles are approximated on construction, which is what both
/// LibreOffice's <c>basegfx::B2DPolygon</c> and every output backend do anyway.
/// </remarks>
public sealed class GraphicsPath
{
    private readonly List<PathCommand> _commands = [];

    /// <summary>The commands making up the path, in order.</summary>
    public IReadOnlyList<PathCommand> Commands => _commands;

    /// <summary>Starts a new subpath at the given point.</summary>
    public GraphicsPath MoveTo(DocPoint point)
    {
        _commands.Add(new PathCommand(PathVerb.MoveTo, point, default, default));
        return this;
    }

    /// <summary>Adds a straight segment.</summary>
    public GraphicsPath LineTo(DocPoint point)
    {
        _commands.Add(new PathCommand(PathVerb.LineTo, point, default, default));
        return this;
    }

    /// <summary>Adds a cubic Bezier segment.</summary>
    public GraphicsPath CubicTo(DocPoint control1, DocPoint control2, DocPoint end)
    {
        _commands.Add(new PathCommand(PathVerb.CubicTo, end, control1, control2));
        return this;
    }

    /// <summary>Closes the current subpath.</summary>
    public GraphicsPath Close()
    {
        _commands.Add(new PathCommand(PathVerb.Close, default, default, default));
        return this;
    }

    /// <summary>
    /// The smallest rectangle round the path, a curve counted where it runs and not where its control
    /// points stand. Empty for a path without points.
    /// </summary>
    public DocRect Bounds()
    {
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        DocPoint at = default;
        bool any = false;

        void Take(double x, double y)
        {
            any = true;
            left = Math.Min(left, x);
            right = Math.Max(right, x);
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
        }

        foreach (PathCommand command in _commands)
        {
            if (command.Verb == PathVerb.Close) continue;

            if (command.Verb == PathVerb.CubicTo)
            {
                foreach (double t in Turns(at.X.Emu, command.Control1.X.Emu, command.Control2.X.Emu, command.Point.X.Emu))
                    Take(Cubic(at.X.Emu, command.Control1.X.Emu, command.Control2.X.Emu, command.Point.X.Emu, t), at.Y.Emu);
                foreach (double t in Turns(at.Y.Emu, command.Control1.Y.Emu, command.Control2.Y.Emu, command.Point.Y.Emu))
                    Take(at.X.Emu, Cubic(at.Y.Emu, command.Control1.Y.Emu, command.Control2.Y.Emu, command.Point.Y.Emu, t));
            }

            at = command.Point;
            Take(at.X.Emu, at.Y.Emu);
        }

        return any
            ? DocRect.FromCorners(
                new DocPoint(Length.FromEmu((long)Math.Round(left)), Length.FromEmu((long)Math.Round(top))),
                new DocPoint(Length.FromEmu((long)Math.Round(right)), Length.FromEmu((long)Math.Round(bottom))))
            : DocRect.Empty;

        static double Cubic(double p0, double p1, double p2, double p3, double t)
        {
            double u = 1 - t;
            return (u * u * u * p0) + (3 * u * u * t * p1) + (3 * u * t * t * p2) + (t * t * t * p3);
        }

        // Where the derivative of one coordinate is zero, strictly inside the segment.
        static IEnumerable<double> Turns(double p0, double p1, double p2, double p3)
        {
            double a = p3 - (3 * p2) + (3 * p1) - p0, b = 2 * (p2 - (2 * p1) + p0), c = p1 - p0;
            if (Math.Abs(a) < 1e-6)
            {
                if (Math.Abs(b) > 1e-6 && -c / b is > 0 and < 1) yield return -c / b;
                yield break;
            }

            double root = (b * b) - (4 * a * c);
            if (root < 0) yield break;

            root = Math.Sqrt(root);
            if ((-b + root) / (2 * a) is > 0 and < 1) yield return (-b + root) / (2 * a);
            if ((-b - root) / (2 * a) is > 0 and < 1) yield return (-b - root) / (2 * a);
        }
    }

    /// <summary>Creates a closed rectangular path.</summary>
    public static GraphicsPath Rectangle(DocRect rect) => new GraphicsPath()
        .MoveTo(new DocPoint(rect.Left, rect.Top))
        .LineTo(new DocPoint(rect.Right, rect.Top))
        .LineTo(new DocPoint(rect.Right, rect.Bottom))
        .LineTo(new DocPoint(rect.Left, rect.Bottom))
        .Close();
}

/// <summary>The kinds of <see cref="PathCommand"/>.</summary>
public enum PathVerb
{
    /// <summary>Start a new subpath.</summary>
    MoveTo,

    /// <summary>Straight segment to the point.</summary>
    LineTo,

    /// <summary>Cubic Bezier segment.</summary>
    CubicTo,

    /// <summary>Close the current subpath.</summary>
    Close,
}

/// <summary>One command in a <see cref="GraphicsPath"/>.</summary>
/// <param name="Verb">Which command this is.</param>
/// <param name="Point">The end point; unused for <see cref="PathVerb.Close"/>.</param>
/// <param name="Control1">First Bezier control point; only for <see cref="PathVerb.CubicTo"/>.</param>
/// <param name="Control2">Second Bezier control point; only for <see cref="PathVerb.CubicTo"/>.</param>
public readonly record struct PathCommand(
    PathVerb Verb,
    DocPoint Point,
    DocPoint Control1,
    DocPoint Control2);
