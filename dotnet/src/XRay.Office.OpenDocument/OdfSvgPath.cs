using System.Globalization;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;

namespace XRay.Office.OpenDocument;

/// <summary>
/// The two ways ODF writes a free outline: SVG path data (<c>svg:d</c>) and a list of points
/// (<c>draw:points</c>).
/// </summary>
/// <remarks>
/// <para>
/// Both are numbers in a space of their own, which <c>svg:viewBox</c> names and the shape's size maps
/// onto the page, so the caller says what one unit is worth and gets lengths back. The grammar is
/// SVG 1.1's, relative and implicit commands, smooth curves and arcs included, because
/// LibreOffice reads the attribute with its general SVG parser
/// (<c>basegfx/source/polygon/b2dsvgpolypolygon.cxx</c>, <c>importFromSvgD</c>).
/// </para>
/// <para>
/// What does not parse ends the path where it stands: the commands before it are drawn, as SVG
/// prescribes for a path in error.
/// </para>
/// </remarks>
public static class OdfSvgPath
{
    /// <summary>Reads path data, each coordinate put through <paramref name="map"/> into EMU.</summary>
    /// <returns>The outline, or null when nothing could be read.</returns>
    public static GraphicsPath? Parse(string? data, AffineTransform map)
    {
        if (string.IsNullOrWhiteSpace(data)) return null;

        Reader reader = new(data);
        GraphicsPath path = new();
        (double X, double Y) at = default, start = default, control = default;
        char previous = ' ';
        char command = ' ';
        bool open = false;

        DocPoint Map(double x, double y) => new(
            Length.FromEmu(Whole((map.A * x) + (map.C * y) + map.E)),
            Length.FromEmu(Whole((map.B * x) + (map.D * y) + map.F)));

        while (reader.More)
        {
            if (reader.Command() is { } stated) command = stated;
            else if (command is 'M') command = 'L';
            else if (command is 'm') command = 'l';
            else if (command is ' ' or 'Z' or 'z') break;

            bool relative = char.IsLower(command);
            char kind = char.ToUpperInvariant(command);
            (double X, double Y) origin = relative ? at : default;

            // Drawing on after a "Z" starts a new subpath at the point the last one began.
            if (!open && kind is not ('M' or 'Z'))
            {
                path.MoveTo(Map(at.X, at.Y));
                start = at;
                open = true;
            }

            double x, y, x1, y1, x2, y2;
            switch (kind)
            {
                case 'M':
                    if (!reader.Pair(out x, out y)) return Finished(path);
                    at = start = (origin.X + x, origin.Y + y);
                    path.MoveTo(Map(at.X, at.Y));
                    open = true;
                    break;

                case 'L':
                    if (!reader.Pair(out x, out y)) return Finished(path);
                    at = (origin.X + x, origin.Y + y);
                    path.LineTo(Map(at.X, at.Y));
                    break;

                case 'H':
                    if (!reader.Number(out x)) return Finished(path);
                    at = (origin.X + x, at.Y);
                    path.LineTo(Map(at.X, at.Y));
                    break;

                case 'V':
                    if (!reader.Number(out y)) return Finished(path);
                    at = (at.X, origin.Y + y);
                    path.LineTo(Map(at.X, at.Y));
                    break;

                case 'C' or 'S':
                    if (kind == 'C')
                    {
                        if (!reader.Pair(out x1, out y1)) return Finished(path);
                        (x1, y1) = (origin.X + x1, origin.Y + y1);
                    }
                    else
                    {
                        (x1, y1) = previous is 'C' or 'S'
                            ? ((2 * at.X) - control.X, (2 * at.Y) - control.Y)
                            : at;
                    }

                    if (!reader.Pair(out x2, out y2) || !reader.Pair(out x, out y)) return Finished(path);
                    control = (origin.X + x2, origin.Y + y2);
                    at = (origin.X + x, origin.Y + y);
                    path.CubicTo(Map(x1, y1), Map(control.X, control.Y), Map(at.X, at.Y));
                    break;

                case 'Q' or 'T':
                    if (kind == 'Q')
                    {
                        if (!reader.Pair(out x1, out y1)) return Finished(path);
                        (x1, y1) = (origin.X + x1, origin.Y + y1);
                    }
                    else
                    {
                        (x1, y1) = previous is 'Q' or 'T'
                            ? ((2 * at.X) - control.X, (2 * at.Y) - control.Y)
                            : at;
                    }

                    if (!reader.Pair(out x, out y)) return Finished(path);
                    (double X, double Y) end = (origin.X + x, origin.Y + y);
                    path.CubicTo(
                        Map(at.X + (2.0 / 3 * (x1 - at.X)), at.Y + (2.0 / 3 * (y1 - at.Y))),
                        Map(end.X + (2.0 / 3 * (x1 - end.X)), end.Y + (2.0 / 3 * (y1 - end.Y))),
                        Map(end.X, end.Y));
                    control = (x1, y1);
                    at = end;
                    break;

                case 'A':
                    if (!reader.Pair(out double rx, out double ry) || !reader.Number(out double turn)
                        || !reader.Flag(out bool large) || !reader.Flag(out bool sweep)
                        || !reader.Pair(out x, out y))
                    {
                        return Finished(path);
                    }

                    end = (origin.X + x, origin.Y + y);
                    Arc(path, Map, at, end, Math.Abs(rx), Math.Abs(ry), turn * Math.PI / 180, large, sweep);
                    at = end;
                    break;

                case 'Z':
                    if (open) path.Close();
                    at = start;
                    open = false;
                    break;

                default:
                    return Finished(path);
            }

            previous = kind;
        }

        return Finished(path);
    }

    /// <summary>Reads a <c>draw:points</c> list as one subpath.</summary>
    public static GraphicsPath? ParsePoints(string? points, AffineTransform map, bool closed)
    {
        if (string.IsNullOrWhiteSpace(points)) return null;

        Reader reader = new(points);
        GraphicsPath path = new();
        while (reader.More && reader.Pair(out double x, out double y))
        {
            DocPoint point = new(
                Length.FromEmu(Whole((map.A * x) + (map.C * y) + map.E)),
                Length.FromEmu(Whole((map.B * x) + (map.D * y) + map.F)));
            if (path.Commands.Count == 0) path.MoveTo(point);
            else path.LineTo(point);
        }

        if (path.Commands.Count < 2) return null;
        return closed ? path.Close() : path;
    }

    /// <summary>The four numbers of an <c>svg:viewBox</c>, or null when it does not state four.</summary>
    public static (double X, double Y, double Width, double Height)? ViewBox(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        Reader reader = new(value);
        return reader.Pair(out double x, out double y) && reader.Pair(out double width, out double height)
            ? (x, y, width, height)
            : null;
    }

    // A coordinate no page can hold would overflow the arithmetic that follows it; it is held to
    // about twelve kilometres instead, which leaves the rest of the outline where it belongs.
    private static long Whole(double emu)
        => double.IsNaN(emu) ? 0 : (long)Math.Round(Math.Clamp(emu, -4.5e11, 4.5e11));

    private static GraphicsPath? Finished(GraphicsPath path) => path.Commands.Count > 1 ? path : null;

    // SVG 1.1's implementation notes, F.6: endpoint parameters to a centre and two angles, then a
    // cubic per quarter turn at most.
    private static void Arc(
        GraphicsPath path,
        Func<double, double, DocPoint> map,
        (double X, double Y) from,
        (double X, double Y) to,
        double rx,
        double ry,
        double turn,
        bool large,
        bool sweep)
    {
        if (from == to) return;
        if (rx == 0 || ry == 0)
        {
            path.LineTo(map(to.X, to.Y));
            return;
        }

        (double sin, double cos) = Math.SinCos(turn);
        double dx = (from.X - to.X) / 2, dy = (from.Y - to.Y) / 2;
        double px = (cos * dx) + (sin * dy), py = (cos * dy) - (sin * dx);

        double grow = (px * px / (rx * rx)) + (py * py / (ry * ry));
        if (grow > 1) (rx, ry) = (rx * Math.Sqrt(grow), ry * Math.Sqrt(grow));

        double below = (rx * rx * py * py) + (ry * ry * px * px);
        double root = Math.Sqrt(Math.Max(0, ((rx * rx * ry * ry) - below) / below));
        if (large == sweep) root = -root;

        double cxp = root * rx * py / ry, cyp = -root * ry * px / rx;
        double cx = (cos * cxp) - (sin * cyp) + ((from.X + to.X) / 2);
        double cy = (sin * cxp) + (cos * cyp) + ((from.Y + to.Y) / 2);

        double first = Math.Atan2((py - cyp) / ry, (px - cxp) / rx);
        double span = Math.Atan2((-py - cyp) / ry, (-px - cxp) / rx) - first;
        if (sweep && span < 0) span += 2 * Math.PI;
        if (!sweep && span > 0) span -= 2 * Math.PI;

        int pieces = Math.Max(1, (int)Math.Ceiling(Math.Abs(span) / (Math.PI / 2) - 1e-9));
        double step = span / pieces;
        double reach = 4.0 / 3 * Math.Tan(step / 4);

        DocPoint At(double ex, double ey) => map(
            cx + (cos * rx * ex) - (sin * ry * ey),
            cy + (sin * rx * ex) + (cos * ry * ey));

        for (int i = 0; i < pieces; i++)
        {
            (double s0, double c0) = Math.SinCos(first + (step * i));
            (double s1, double c1) = Math.SinCos(first + (step * (i + 1)));
            path.CubicTo(
                At(c0 - (reach * s0), s0 + (reach * c0)),
                At(c1 + (reach * s1), s1 - (reach * c1)),
                i == pieces - 1 ? map(to.X, to.Y) : At(c1, s1));
        }
    }

    private struct Reader(string text)
    {
        private int _at;

        public bool More
        {
            get
            {
                while (_at < text.Length && (char.IsWhiteSpace(text[_at]) || text[_at] == ',')) _at++;
                return _at < text.Length;
            }
        }

        public char? Command()
            => More && char.IsAsciiLetter(text[_at]) ? text[_at++] : null;

        public bool Pair(out double x, out double y)
        {
            y = 0;
            return Number(out x) && Number(out y);
        }

        // A flag is one digit and may touch what follows it: "a1 1 0 01 5 5".
        public bool Flag(out bool value)
        {
            value = false;
            if (!More || text[_at] is not ('0' or '1')) return false;
            value = text[_at++] == '1';
            return true;
        }

        public bool Number(out double value)
        {
            value = 0;
            if (!More) return false;

            int start = _at;
            if (text[_at] is '+' or '-') _at++;
            while (_at < text.Length && char.IsAsciiDigit(text[_at])) _at++;
            if (_at < text.Length && text[_at] == '.')
            {
                _at++;
                while (_at < text.Length && char.IsAsciiDigit(text[_at])) _at++;
            }

            if (_at < text.Length && text[_at] is 'e' or 'E')
            {
                int exponent = _at++;
                if (_at < text.Length && text[_at] is '+' or '-') _at++;
                if (_at >= text.Length || !char.IsAsciiDigit(text[_at])) _at = exponent;
                while (_at < text.Length && char.IsAsciiDigit(text[_at])) _at++;
            }

            if (double.TryParse(
                    text.AsSpan(start, _at - start), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && double.IsFinite(value))
            {
                return true;
            }

            _at = start;
            return false;
        }
    }
}
