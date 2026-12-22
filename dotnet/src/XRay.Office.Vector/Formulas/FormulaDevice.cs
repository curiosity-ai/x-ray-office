using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.Text.Fonts;
using XRay.Office.Text.Itemisation;
using XRay.Office.Text.Shaping;

namespace XRay.Office.Vector.Formulas;

/// <summary>A font as a formula node holds it: <c>SmFace</c> (<c>starmath/source/utility.cxx</c>).</summary>
/// <param name="Family">The family asked for.</param>
/// <param name="Height">The height, in twips.</param>
/// <param name="Width">The average width, or 0 for the face's own.</param>
/// <param name="IsBold">Whether it is bold.</param>
/// <param name="IsItalic">Whether it is italic.</param>
/// <param name="Colour">The colour, or null for the automatic one.</param>
/// <param name="FrozenBorder">The border width fixed before a change of size, or -1.</param>
internal readonly record struct FormulaFont(
    string Family,
    long Height,
    long Width = 0,
    bool IsBold = false,
    bool IsItalic = false,
    uint? Colour = null,
    long FrozenBorder = -1)
{
    /// <summary>The smallest height, 2 pt.</summary>
    public const long MinimumHeight = 40;

    /// <summary>
    /// A bound no formula reaches, so that a hostile nest of brackets cannot overflow the arithmetic.
    /// </summary>
    public const long MaximumExtent = 20_000_000;

    /// <summary>The empty margin kept round a node.</summary>
    public long BorderWidth => FrozenBorder < 0 ? Height / 20 : FrozenBorder;

    /// <summary>The font at another size.</summary>
    public FormulaFont Sized(long width, long height) => this with
    {
        Width = Math.Clamp(width, 0, MaximumExtent),
        Height = Math.Clamp(height, MinimumHeight, MaximumExtent),
    };

    /// <summary>The font scaled by a factor.</summary>
    public FormulaFont Scaled(double factor) => Sized(Clip(Width * factor), Clip(Height * factor));

    /// <summary>The font with its border width kept through later changes of size.</summary>
    public FormulaFont WithFrozenBorder() => this with { FrozenBorder = Height / 20 };

    private static long Clip(double value) => (long)Math.Clamp(value, 0, MaximumExtent);
}

/// <summary>What a font says about a text, in twips and measured from the top of the line.</summary>
internal readonly record struct FormulaTextMetrics(
    long Width, long Height, long Ascent, long InkLeft, long InkTop, long InkRight, long InkBottom);

/// <summary>
/// Measures and draws formula text the way the reference device does.
/// </summary>
/// <remarks>
/// <para>
/// LibreOffice formats a formula in twips on a virtual device of 8640 dpi, six pixels to the twip
/// (<c>RefDevMode::MSO1</c>). A font's size, ascent and descent are whole pixels there while advances are not, and a glyph's ink is widened outwards to whole twips
/// (<c>OutputDevice::GetTextBoundRect</c>). A formula's own size is a sum of such numbers, so they are
/// reproduced here rather than approximated.
/// </para>
/// <para>
/// Where a face lacks a character the fallback faces draw it, with their own ink, exactly as in the text
/// round the formula.
/// </para>
/// </remarks>
internal sealed class FormulaDevice(SystemFontResolver resolver, ITextShaper? shaper = null)
{
    private const double PixelsPerTwip = 6;

    /// <summary>The size above which <c>SmGetGlyphBoundRect</c> measures a smaller font and scales up.</summary>
    private const long LargestMeasuredHeight = 2000;

    private readonly ITextShaper _shaper = shaper ?? TextShaper.Default;
    private readonly Dictionary<(string, bool, bool), (OpenTypeFace Face, FontReference Reference)?> _faces = [];
    private readonly Dictionary<(string, string, bool, bool), Line> _lines = [];

    /// <summary>One glyph of a shaped line, in ems from the line's start.</summary>
    private readonly record struct Placed(ushort Glyph, int Cluster, double X, double Y, double Advance);

    /// <summary>A stretch of one face.</summary>
    private sealed record Stretch(OpenTypeFace Face, FontReference Reference, int Start, int Length, List<Placed> Glyphs);

    /// <summary>A shaped text, in ems. The ink is measured from the baseline, upwards positive.</summary>
    private sealed record Line(
        List<Stretch> Stretches, double Advance, double Ascent, double Descent,
        double InkLeft, double InkRight, double InkTop, double InkBottom, bool HasInk);

    private readonly bool _hasMathFont = resolver.Index.Has(FormulaFormat.MathFamily);

    /// <summary>The font's own average width, for one that states none: its height in whole pixels.</summary>
    public static long NaturalWidth(in FormulaFont font) => ToTwips(ToPixels(font.Height));

    /// <summary>Measures a text.</summary>
    public FormulaTextMetrics Measure(string text, in FormulaFont font)
    {
        if (LineOf(text, font) is not { } line) return new FormulaTextMetrics(0, font.Height, font.Height * 4 / 5, 0, 0, -1, -1);

        (double scaleX, double scaleY) = Scales(font);
        double ascent = Whole(line.Ascent * scaleY);
        double descent = Whole(line.Descent * scaleY);

        long width = ToTwips(line.Advance * scaleX);
        long height = ToTwips(ascent + descent);
        long baseline = ToTwips(ascent);

        if (!line.HasInk)
            // A space has an empty box at its origin, not the box of its advance.
            return new FormulaTextMetrics(width, height, baseline, 0, baseline, 0, baseline);

        long factor = 1;
        while (font.Height > LargestMeasuredHeight * factor) factor *= 2;

        long shift = 0;
        if (factor > 1)
        {
            FormulaFont smaller = font with { Width = font.Width / factor, Height = font.Height / factor };
            (scaleX, scaleY) = Scales(smaller);
            ascent = Whole(line.Ascent * scaleY);
            shift = baseline - (ToTwips(ascent) * factor);
        }

        return new FormulaTextMetrics(
            width,
            height,
            baseline,
            Down(line.InkLeft * scaleX) * factor,
            (Down(ascent - (line.InkTop * scaleY)) * factor) + shift,
            Up(line.InkRight * scaleX) * factor,
            (Up(ascent - (line.InkBottom * scaleY)) * factor) + shift);
    }

    /// <summary>Draws a text stretched to a width: <c>DrawStretchText</c>.</summary>
    public void Draw(IDrawingSink sink, string text, in FormulaFont font, long x, long baseline, long width, Paint paint)
    {
        if (LineOf(text, font) is not { } line) return;

        double natural = line.Advance * font.Height;
        double scale = natural > 0 && width > 0 ? width / natural : 1;
        double em = font.Height;

        foreach (Stretch stretch in line.Stretches)
        {
            if (stretch.Glyphs.Count == 0) continue;

            double start = stretch.Glyphs[0].X;
            List<PositionedGlyph> glyphs = new(stretch.Glyphs.Count);
            List<int> clusters = new(stretch.Glyphs.Count);
            foreach (Placed glyph in stretch.Glyphs)
            {
                glyphs.Add(new PositionedGlyph(
                    glyph.Glyph,
                    new DocPoint(Twips((glyph.X - start) * em * scale), Twips(-glyph.Y * em)),
                    Twips(glyph.Advance * em * scale)));
                clusters.Add(glyph.Cluster - stretch.Start);
            }

            sink.DrawGlyphRun(
                new GlyphRun
                {
                    Font = stretch.Reference,
                    FontSize = Length.FromTwips(font.Height),
                    Origin = new DocPoint(Twips(x + (start * em * scale)), Length.FromTwips(baseline)),
                    Glyphs = glyphs,
                    Text = text.Substring(stretch.Start, stretch.Length),
                    ClusterMap = clusters,
                    WidthScale = scale,
                },
                paint);
        }
    }

    private static (double X, double Y) Scales(in FormulaFont font)
    {
        double height = ToPixels(font.Height);
        return (font.Width == 0 ? height : Math.Max(1, ToPixels(font.Width)), height);
    }

    private static double Whole(double pixels) => Math.Round(pixels, MidpointRounding.AwayFromZero);

    private static long ToPixels(long twips) => (long)Math.Round(twips * PixelsPerTwip, MidpointRounding.AwayFromZero);

    private static long ToTwips(double pixels) => (long)Math.Round(pixels / PixelsPerTwip, MidpointRounding.AwayFromZero);

    private static long Down(double pixels) => (long)Math.Floor(Math.Round(pixels / PixelsPerTwip, 5));

    private static long Up(double pixels) => (long)Math.Ceiling(Math.Round(pixels / PixelsPerTwip, 5));

    private static Length Twips(double twips) => Length.FromEmu((long)Math.Round(twips * Length.EmuPerTwip));

    private (OpenTypeFace Face, FontReference Reference)? FaceOf(string family, bool bold, bool italic)
    {
        if (_faces.TryGetValue((family, bold, italic), out var known)) return known;

        (OpenTypeFace, FontReference)? found = null;
        try
        {
            FontReference reference = resolver.Resolve(new FontRequest(family, bold ? 700 : 400, italic));
            if (reference.FaceKey.Length > 0) found = (resolver.LoadOpenType(reference), reference);
        }
        catch (Exception exception) when (exception is Core.MalformedDocumentException or IOException)
        {
            // A face that cannot be read draws nothing; the formula keeps its room.
        }

        _faces[(family, bold, italic)] = found;
        return found;
    }

    private Line? LineOf(string text, in FormulaFont font)
    {
        if (FaceOf(font.Family, font.IsBold, font.IsItalic) is not { } primary) return null;
        if (_lines.TryGetValue((text, font.Family, font.IsBold, font.IsItalic), out Line? known)) return known;

        Line line = Shape(_hasMathFont ? text : WithoutMathFont(text), primary.Face, primary.Reference, font.IsItalic);
        _lines[(text, font.Family, font.IsBold, font.IsItalic)] = line;
        return line;
    }

    /// <summary>
    /// The combining marks Math draws on their own as accents, as the signs that look like them. OpenSymbol has
    /// them as such; other fonts put a dotted circle under them.
    /// </summary>
    private static string WithoutMathFont(string text) => text switch
    {
        "\u20D7" => "\u2192",
        "\u20D6" => "\u2190",
        "\u20D1" => "\u21C0",
        "\u20D0" => "\u21BC",
        "\u20DB" => "\u22EF",
        _ => text,
    };

    /// <summary>
    /// A glyph's ink. A face whose outlines are not TrueType is given its advance and the height of a
    /// capital, which keeps its neighbours clear of it.
    /// </summary>
    private static (double Left, double Bottom, double Right, double Top)? InkOf(
        OpenTypeFace face, in ShapedGlyph glyph, double em, double shear)
    {
        if (!GlyphInkExtents.CanMeasure(face)) return (0, 0, glyph.Advance, em * 0.7);
        if (GlyphInkExtents.Rectangle(face, glyph.GlyphId) is not { } box) return null;
        if (shear == 0 || GlyphOutlines.Of(face, glyph.GlyphId, Length.FromEmu((long)em * OutlineScale)) is not { } outline)
            return (box.Left, box.Bottom, box.Right, box.Top);

        // A slanted box is wider than the slanted glyph: the foot of a floor bracket leans less than its top.
        (double left, double right) = Slanted(outline, shear);
        return left > right ? null : (left, box.Bottom, right, box.Top);
    }

    /// <summary>
    /// The slant given to an upright face when it is measured, <c>ARTIFICIAL_ITALIC_SKEW</c>. The PDF
    /// export draws it with a slightly larger one, <see cref="FontReference.SyntheticObliqueShear"/>.
    /// </summary>
    private const double MeasuredShear = 1.0 / 3;

    /// <summary>How finely an outline is read, in steps to the design unit.</summary>
    private const int OutlineScale = 1000;

    private static (double Left, double Right) Slanted(GraphicsPath outline, double shear)
    {
        double left = double.MaxValue, right = double.MinValue, from = 0;
        double At(DocPoint point) => (point.X.Emu - (shear * point.Y.Emu)) / OutlineScale;
        void Take(double x) => (left, right) = (Math.Min(left, x), Math.Max(right, x));

        foreach (PathCommand command in outline.Commands)
        {
            if (command.Verb == PathVerb.Close) continue;

            double to = At(command.Point);
            Take(to);
            if (command.Verb == PathVerb.CubicTo)
            {
                // The curve's own extremes, where its derivative is zero.
                double first = At(command.Control1);
                double second = At(command.Control2);
                double a = to - (3 * second) + (3 * first) - from;
                double b = 2 * (second - (2 * first) + from);
                double c = first - from;
                double root = Math.Sqrt(Math.Max(0, (b * b) - (4 * a * c)));
                foreach (double t in (ReadOnlySpan<double>)
                    [Math.Abs(a) < 1e-6 ? -c / b : (-b + root) / (2 * a), (-b - root) / (2 * a)])
                {
                    if (t is not (> 0 and < 1)) continue;
                    double u = 1 - t;
                    Take((u * u * u * from) + (3 * u * u * t * first) + (3 * u * t * t * second) + (t * t * t * to));
                }
            }

            from = to;
        }

        return (left, right);
    }

    private Line Shape(string text, OpenTypeFace primary, FontReference primaryReference, bool italic)
    {
        LineMetrics metrics = LineSpacing.Resolve(primary);
        double units = Math.Max(1, primary.UnitsPerEm);

        List<Stretch> stretches = [];
        double pen = 0;
        double left = double.MaxValue, right = double.MinValue, top = double.MinValue, bottom = double.MaxValue;

        foreach (FaceRun run in FontItemiser.Split(text, 0, text.Length, primary, resolver))
        {
            FontReference reference = primaryReference;
            if (run.IsFallback)
            {
                if (resolver.ReferenceFor(run.Face) is not { } fallback) continue;
                reference = fallback with { SyntheticOblique = italic && !run.Face.IsItalic };
            }

            double shear = reference.SyntheticOblique ? MeasuredShear : 0;
            ShapedText shaped = _shaper.Shape(run.Face, text.AsSpan(run.Start, run.Length));
            double em = shaped.UnitsPerEm > 0 ? shaped.UnitsPerEm : units;
            List<Placed> glyphs = new(shaped.Glyphs.Count);

            foreach (ShapedGlyph glyph in shaped.Glyphs)
            {
                double x = pen + (glyph.OffsetX / em);
                double y = glyph.OffsetY / em;
                glyphs.Add(new Placed(glyph.GlyphId, glyph.Cluster + run.Start, x, y, glyph.Advance / em));
                pen += glyph.Advance / em;

                if (InkOf(run.Face, glyph, em, shear) is not { } ink) continue;

                left = Math.Min(left, x + (ink.Left / em));
                right = Math.Max(right, x + (ink.Right / em));
                top = Math.Max(top, y + (ink.Top / em));
                bottom = Math.Min(bottom, y + (ink.Bottom / em));
            }

            stretches.Add(new Stretch(run.Face, reference, run.Start, run.Length, glyphs));
        }

        bool hasInk = left < right && bottom < top;
        return new Line(
            stretches, pen, metrics.Ascent / units, metrics.Descent / units,
            hasInk ? left : 0, hasInk ? right : 0, hasInk ? top : 0, hasInk ? bottom : 0, hasInk);
    }
}
