using System.Buffers.Binary;
using System.Text;
using XRay.Office.Core.Diagnostics;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.Vector.Metafiles;

namespace XRay.Office.Vector.Svm;

/// <summary>
/// Replays a StarView metafile's actions onto a display list.
/// </summary>
/// <remarks>
/// <para>
/// <c>SvmReader</c>, <c>vcl/source/filter/svm/SvmReader.cxx</c>. After the six letters <c>VCLMTF</c>
/// comes a header, and then the actions: a type, and a record that states its own version and length, so an
/// action not known here is stepped over whole.
/// </para>
/// <para>
/// Lines, shapes, text, rectangular clips and bitmaps are drawn. Gradients, hatches, wallpapers,
/// free-form clips and the pictures nested in a transparent or an EPS action are not, and each kind says
/// so once in the diagnostics.
/// </para>
/// </remarks>
internal sealed class SvmReader
{
    private const int HeaderLength = 6;
    private const int MostSaved = 1024;

    /// <summary>EMUs in one unit of each <c>MapUnit</c>, hundredths of a millimetre first; a pixel is 1/96 in.</summary>
    private static readonly double[] UnitEmu =
        [360, 3600, 36000, 360000, 914.4, 9144, 91440, 914400, 12700, 635, 9525];

    private readonly ReadOnlyMemory<byte> _bytes;
    private readonly List<Diagnostic> _diagnostics;
    private readonly MetafileTextEngine _text;
    private readonly DisplayList _list = new();
    private readonly MetafileDeviceContext _context = new();
    private readonly MetafileBudget _budget;
    private readonly MetafilePainter _painter;
    private readonly Stack<Saved> _saved = new();
    private readonly HashSet<int> _reported = [];

    private Map _map = new(0, 0, 360, 360);

    /// <summary><c>RTL_TEXTENCODING_UNICODE</c>.</summary>
    private const int Utf16Encoding = 0xFFFF;

    /// <summary>
    /// Whether the last font names UTF-16 as its encoding, in which the first copy of each text is then written
    /// (<c>SvStream::ReadUniOrByteString</c>): OpenSymbol does, so every operator of a formula.
    /// </summary>
    private bool _writesUtf16;

    /// <summary>Whether the last font states a width of its own.</summary>
    private bool _setsWidth;

    public SvmReader(
        ReadOnlyMemory<byte> bytes, VectorLimits limits, List<Diagnostic> diagnostics, MetafileTextEngine text)
    {
        _bytes = bytes;
        _diagnostics = diagnostics;
        _text = text;
        _budget = new MetafileBudget(limits);
        _painter = new MetafilePainter(_list, _context, _budget);
    }

    /// <summary>The recorded picture.</summary>
    public DisplayList Content => _list;

    /// <summary>True when a limit or the file's end stopped the replay early.</summary>
    public bool IsTruncated { get; private set; }

    /// <summary>The picture's own rectangle.</summary>
    public DocRect ViewBox { get; private set; }

    /// <summary>True for a file that starts as this format does.</summary>
    public static bool Looks(ReadOnlySpan<byte> data) => data.StartsWith("VCLMTF"u8);

    /// <summary>Reads the whole file, or returns false when its header states no picture.</summary>
    public bool Read()
    {
        if (!Looks(_bytes.Span)) return false;

        Cursor file = new(_bytes.Span[HeaderLength..]);
        Cursor header = file.Record(out _);

        header.UInt32();
        if (ReadMap(ref header, relativeTo: null) is not { } map) return false;
        _map = map;

        (int width, int height) = (header.Int32(), header.Int32());
        uint count = header.UInt32();
        if (header.Failed || width <= 0 || height <= 0) return false;

        ViewBox = new DocRect(
            Length.Zero, Length.Zero, Emu(width * _map.ScaleX), Emu(height * _map.ScaleY));
        if (ViewBox.IsEmpty) return false;

        _context.Pen = new MetafilePen(Colour.Black, Length.Zero);
        _context.Brush = new MetafileBrush(BrushStyle.Solid, Colour.White);
        _context.IsBrushSelected = true;

        for (uint i = 0; i < count; i++)
        {
            if (!_budget.ChargeRecord()) break;

            int type = file.UInt16();
            Cursor action = file.Record(out int version);
            if (file.Failed) break;
            Replay(type, version, ref action);
        }

        _painter.Finish();

        IsTruncated = _budget.IsExhausted || file.Failed;
        if (_budget.Truncation("StarView metafile") is { } cut) _diagnostics.Add(cut);
        return true;
    }

    private void Replay(int type, int version, ref Cursor data)
    {
        switch (type)
        {
            case 100: // a pixel, in a colour of its own
            {
                DocPoint at = Point(ref data);
                Colour colour = ReadColour(ref data);
                if (!data.Failed) Dot(at, colour);
                break;
            }

            case 101:
            {
                DocPoint at = Point(ref data);
                if (!data.Failed && !_context.Pen.IsNull) Dot(at, _context.Pen.Colour);
                break;
            }

            case 102:
            {
                GraphicsPath line = new GraphicsPath().MoveTo(Point(ref data)).LineTo(Point(ref data));
                if (!data.Failed) StrokeLine(line, version >= 2 ? ReadLine(ref data) : default);
                break;
            }

            case 103:
                if (Rectangle(ref data) is { } rectangle && Draws()) _painter.FillAndStroke(GraphicsPath.Rectangle(rectangle));
                break;

            case 104:
                if (Rectangle(ref data) is { } rounded)
                {
                    Length across = Emu(data.UInt32() * _map.ScaleX), down = Emu(data.UInt32() * _map.ScaleY);
                    if (!data.Failed && Draws())
                        _painter.FillAndStroke(MetafileGeometry.RoundRectangle(rounded, across, down));
                }

                break;

            case 105:
                if (Rectangle(ref data) is { } round && Draws()) _painter.FillAndStroke(MetafileGeometry.Ellipse(round));
                break;

            case 106: Arc(ref data, MetafileGeometry.ArcClosure.Open); break;
            case 107: Arc(ref data, MetafileGeometry.ArcClosure.Pie); break;
            case 108: Arc(ref data, MetafileGeometry.ArcClosure.Chord); break;

            case 109:
            {
                GraphicsPath path = new();
                List<DocPoint> points = Points(ref data);
                Line line = version >= 2 ? ReadLine(ref data) : default;
                Add(path, version >= 3 && data.Byte() != 0 ? Curved(ref data) : (points, null), closes: false);
                if (Draws(path)) StrokeLine(path, line);
                break;
            }

            case 110:
            {
                GraphicsPath path = new();
                List<DocPoint> points = Points(ref data);
                Add(path, version >= 2 && data.Byte() != 0 ? Curved(ref data) : (points, null), closes: true);
                if (Draws(path)) _painter.FillAndStroke(path);
                break;
            }

            case 111:
            {
                if (Shapes(ref data, version >= 2) is { } path && Draws(path)) _painter.FillAndStroke(path);
                break;
            }

            case 112: Text(ref data, version, hasArray: false, stretches: false); break;
            case 113: Text(ref data, version, hasArray: true, stretches: false); break;
            case 114: Text(ref data, version, hasArray: false, stretches: true); break;

            // The picture is written first and says how long it is only by being read, but where it goes is
            // always the last thing in the record.
            case 116 or 119: Bitmap(data.Rest, trailing: 8); break;
            case 117 or 120: Bitmap(data.Rest, trailing: 16); break;
            case 118 or 121: Bitmap(data.Rest, trailing: 32); break;

            case 129:
                _context.Clip = _context.Clip.Clone();
                if (Rectangle(ref data) is { } kept) _context.Clip.Intersect(kept);
                break;

            case 132:
            {
                Colour colour = ReadColour(ref data);
                _context.Pen = data.Byte() == 0 ? MetafilePen.None : new MetafilePen(colour, Length.Zero);
                break;
            }

            case 133:
            {
                Colour colour = ReadColour(ref data);
                _context.Brush = data.Byte() == 0 ? MetafileBrush.None : new MetafileBrush(BrushStyle.Solid, colour);
                break;
            }

            case 134: _context.TextColour = ReadColour(ref data); break;

            case 136:
                _context.TextAlignment = data.UInt16() switch
                {
                    0 => TextAlignment.Default,
                    2 => TextAlignment.Bottom,
                    _ => TextAlignment.Baseline,
                };
                break;

            case 137:
                if (ReadMap(ref data, _map) is { } map) _map = map;
                break;

            case 138: ReadFont(ref data); break;

            case 139:
                if (_saved.Count < MostSaved)
                {
                    _saved.Push(new Saved(
                        data.UInt16(), _map, _context.Pen, _context.Brush, _context.Font, _context.TextColour,
                        _context.TextAlignment, _context.Clip));
                }

                break;

            case 140:
                if (_saved.TryPop(out Saved? saved)) Restore(saved);
                break;

            case 142:
            {
                if (Shapes(ref data, mayCurve: false) is not { } path || !Draws(path)) break;
                int transparency = Math.Clamp((int)data.UInt16(), 0, 100);
                if (_context.Brush.IsNull) break;
                _painter.FillWith(
                    path, Paint.Solid(_context.Brush.Colour.WithAlpha((byte)(255 * (100 - transparency) / 100))));
                break;
            }

            // Colours of a text's background and lines, layout hints, language, and comments: nothing drawn.
            case 0 or 135 or 141 or 144 or 145 or 146 or 149 or 150 or 151 or 512: break;

            default:
                if (_reported.Add(type))
                {
                    _diagnostics.Add(new Diagnostic(
                        DiagnosticSeverity.Warning, "PL6036",
                        $"A StarView metafile's action {type} is not drawn."));
                }

                break;
        }
    }

    private bool Draws() => _budget.ChargeCommand();

    private bool Draws(GraphicsPath path)
        => path.Commands.Count > 0 && _budget.ChargeSegments(path.Commands.Count) && _budget.ChargeCommand();

    private void Dot(DocPoint at, Colour colour)
    {
        if (!Draws()) return;
        DocRect one = new(at.X, at.Y, Emu(_map.ScaleX), Emu(_map.ScaleY));
        _painter.FillWith(GraphicsPath.Rectangle(one), Paint.Solid(colour));
    }

    /// <summary>A line of the pen's colour, in the width and the dashes the action states.</summary>
    private void StrokeLine(GraphicsPath path, Line line)
    {
        if (line.IsNothing || _context.Pen.IsNull || !Draws()) return;

        _painter.StrokeWith(path, new Stroke(
            Paint.Solid(_context.Pen.Colour), Emu(line.Width * _map.ScaleX), LineCap.Butt,
            LineJoin.Round, 10, line.Dashes is { Count: > 0 } dashes
                ? [.. dashes.Select(dash => Emu(dash * _map.ScaleX))]
                : null));
    }

    private void Arc(ref Cursor data, MetafileGeometry.ArcClosure closure)
    {
        if (Rectangle(ref data) is not { } bounds) return;
        DocPoint start = Point(ref data), end = Point(ref data);
        if (data.Failed || !Draws()) return;

        GraphicsPath path = MetafileGeometry.Arc(bounds, start, end, closure);
        if (closure == MetafileGeometry.ArcClosure.Open) _painter.Stroke(path);
        else _painter.FillAndStroke(path);
    }

    private void Text(ref Cursor data, int version, bool hasArray, bool stretches)
    {
        DocPoint at = Point(ref data);
        string text = _writesUtf16 ? data.LongWideText() : data.ByteText();
        uint width = stretches ? data.UInt32() : 0;
        int from = data.UInt16(), length = data.UInt16();

        List<int> ends = [];
        if (hasArray)
        {
            int count = data.Int32();
            if (!data.Holds(count, 4)) return;
            for (int i = 0; i < count; i++) ends.Add(data.Int32());
        }

        if (version >= 2) text = data.WideText();
        if (data.Failed) return;

        from = Math.Min(from, text.Length);
        length = Math.Min(length, text.Length - from);
        text = text.Substring(from, length);
        if (text.Length == 0 || !Draws()) return;

        double glyphScale = 1;

        // The array holds where each character ends, measured from the text's start.
        List<Length>? advances = null;
        if (ends.Count >= length)
        {
            advances = new(length);
            for (int i = 0; i < length; i++)
                advances.Add(Emu(((double)ends[i] - (i == 0 ? 0 : ends[i - 1])) * _map.ScaleX));
        }
        else if (width > 0 && _text.Measure(text, _context.Font) is var natural && natural > Length.Zero)
        {
            double scale = glyphScale = width * _map.ScaleX / natural.Emu;
            advances = [.. text.Select(character => _text.Measure(character.ToString(), _context.Font) * scale)];
        }

        if (_text.Layout(text, _context.Font, at, _context.TextAlignment, advances) is not { } laid) return;

        foreach (GlyphRun run in laid.Runs)
        {
            // A font of a stated width is wider or narrower than its height gives, and the text's own width says
            // by how much: the signs of a formula that grow in height only, such as a root's.
            _painter.DrawGlyphRun(
                _setsWidth && glyphScale != 1 ? run with { WidthScale = glyphScale } : run,
                _context.Font.Escapement * Math.PI / 1800.0);
        }
    }

    /// <summary>A bitmap, whose place is the last points and sizes of its record.</summary>
    private void Bitmap(ReadOnlySpan<byte> record, int trailing)
    {
        if (record.Length < trailing + DeviceIndependentBitmap.FileHeaderSize || !record.StartsWith("BM"u8)) return;
        if (DeviceIndependentBitmap.Read(record[DeviceIndependentBitmap.FileHeaderSize..]) is not { } bitmap)
        {
            if (_reported.Add(-1))
            {
                _diagnostics.Add(new Diagnostic(
                    DiagnosticSeverity.Warning, "PL6036", "A StarView metafile's bitmap could not be read."));
            }

            return;
        }

        Cursor place = new(record[^trailing..]);
        DocPoint at = Point(ref place);
        DocSize size = trailing == 8
            ? new DocSize(Emu(bitmap.Width * UnitEmu[^1]), Emu(bitmap.Height * UnitEmu[^1]))
            : new DocSize(Emu(place.Int32() * _map.ScaleX), Emu(place.Int32() * _map.ScaleY));
        DocRect target = new(at.X, at.Y, size.Width, size.Height);
        if (target.IsEmpty || !Draws()) return;

        DocRect whole = target;
        if (trailing == 32)
        {
            // Only a part of the bitmap goes there, so the whole is placed round it and cut back.
            (int x, int y, int width, int height) = (place.Int32(), place.Int32(), place.Int32(), place.Int32());
            if (width <= 0 || height <= 0) return;
            double across = (double)size.Width.Emu / width, down = (double)size.Height.Emu / height;
            whole = new DocRect(
                at.X - Emu(x * across), at.Y - Emu(y * down), Emu(bitmap.Width * across), Emu(bitmap.Height * down));
        }

        _painter.DrawImage(bitmap.Image, whole, whole == target ? null : target);
    }

    private void ReadFont(ref Cursor data)
    {
        Cursor font = data.Record(out _);

        string family = font.ByteText();
        font.ByteText();
        (int width, int height) = (font.Int32(), font.Int32());
        int encoding = font.UInt16();
        for (int i = 0; i < 2; i++) font.UInt16();
        int weight = font.UInt16();
        bool underlined = font.UInt16() is not (0 or 4);
        bool struck = font.UInt16() is not (0 or 3);
        bool italic = font.UInt16() is 1 or 2;
        font.UInt16();
        font.UInt16();
        int turn = font.Int16();
        if (font.Failed) return;

        _writesUtf16 = encoding == Utf16Encoding;
        _setsWidth = width != 0;
        int semicolon = family.IndexOf(';', StringComparison.Ordinal);
        _context.Font = new MetafileFont(
            semicolon < 0 ? family : family[..semicolon],
            Emu(Math.Abs((double)height) * _map.ScaleY),
            weight == 0 ? 400 : Math.Clamp((weight - 1) * 100, 100, 900),
            italic, underlined, struck, turn);
    }

    /// <summary>
    /// The units the coordinates that follow are in, or null when the record states none this can use.
    /// </summary>
    /// <remarks>
    /// A coordinate is moved by the origin and then scaled, so the origin is in the same units. The relative
    /// mode scales the one in force instead of naming a unit.
    /// </remarks>
    private static Map? ReadMap(ref Cursor data, Map? relativeTo)
    {
        Cursor map = data.Record(out _);

        int unit = map.Int16();
        (int x, int y) = (map.Int32(), map.Int32());
        double across = Fraction(ref map), down = Fraction(ref map);
        bool simple = map.Byte() != 0;
        if (map.Failed) return null;
        if (simple) (x, y, across, down) = (0, 0, 1, 1);
        if (!(across is > 0 and < 1e9) || !(down is > 0 and < 1e9)) return null;

        if (unit == 13 && relativeTo is { } outer)
        {
            // x' = (x + inner) * scale + outer, all in the outer's units.
            double scaleX = outer.ScaleX * across, scaleY = outer.ScaleY * down;
            return scaleX is > 0 and < 1e15 && scaleY is > 0 and < 1e15
                ? new Map(x + (outer.X / across), y + (outer.Y / down), scaleX, scaleY)
                : null;
        }

        return (uint)unit < (uint)UnitEmu.Length
            ? new Map(x, y, UnitEmu[unit] * across, UnitEmu[unit] * down)
            : null;

        static double Fraction(ref Cursor from)
        {
            int over = from.Int32(), under = from.Int32();
            return under == 0 ? 0 : (double)over / under;
        }
    }

    private void Restore(Saved saved)
    {
        if ((saved.What & 0x0001) != 0) _context.Pen = saved.Pen;
        if ((saved.What & 0x0002) != 0) _context.Brush = saved.Brush;
        if ((saved.What & 0x0004) != 0) _context.Font = saved.Font;
        if ((saved.What & 0x0008) != 0) _context.TextColour = saved.TextColour;
        if ((saved.What & 0x0010) != 0) _map = saved.Map;
        if ((saved.What & 0x0020) != 0) _context.Clip = saved.Clip;
        if ((saved.What & 0x0100) != 0) _context.TextAlignment = saved.Alignment;
    }

    private DocPoint Point(ref Cursor data)
    {
        int x = data.Int32(), y = data.Int32();
        return new DocPoint(Emu((x + _map.X) * _map.ScaleX), Emu((y + _map.Y) * _map.ScaleY));
    }

    private DocRect? Rectangle(ref Cursor data)
    {
        (int left, int top, int right, int bottom) = (data.Int32(), data.Int32(), data.Int32(), data.Int32());

        // How an empty rectangle is written.
        const int Empty = -32767;
        if (data.Failed || right == Empty || bottom == Empty) return null;

        return new DocRect(
            Emu((Math.Min(left, right) + _map.X) * _map.ScaleX), Emu((Math.Min(top, bottom) + _map.Y) * _map.ScaleY),
            Emu(Math.Abs((double)right - left) * _map.ScaleX), Emu(Math.Abs((double)bottom - top) * _map.ScaleY));
    }

    private List<DocPoint> Points(ref Cursor data)
    {
        int count = data.UInt16();
        List<DocPoint> points = [];
        if (!data.Holds(count, 8)) return points;
        for (int i = 0; i < count; i++) points.Add(Point(ref data));
        return points;
    }

    /// <summary>A polygon with flags, which say which of its points are a curve's handles.</summary>
    private (List<DocPoint> Points, byte[]? Flags) Curved(ref Cursor data)
    {
        Cursor polygon = data.Record(out _);
        List<DocPoint> points = Points(ref polygon);
        return (points, polygon.Byte() != 0 ? polygon.Bytes(points.Count) : null);
    }

    private GraphicsPath? Shapes(ref Cursor data, bool mayCurve)
    {
        int count = data.UInt16();
        if (!data.Holds(count, 2)) return null;

        List<(List<DocPoint>, byte[]?)> shapes = new(count);
        for (int i = 0; i < count && !data.Failed; i++) shapes.Add((Points(ref data), null));

        if (mayCurve)
        {
            for (int left = data.UInt16(); left > 0 && !data.Failed; left--)
            {
                int index = data.UInt16();
                (List<DocPoint>, byte[]?) curved = Curved(ref data);
                if (index < shapes.Count) shapes[index] = curved;
            }
        }

        GraphicsPath path = new();
        foreach ((List<DocPoint>, byte[]?) shape in shapes) Add(path, shape, closes: true);
        return path;
    }

    private static void Add(GraphicsPath path, (List<DocPoint> Points, byte[]? Flags) shape, bool closes)
    {
        const byte Handle = 2;
        (List<DocPoint> points, byte[]? flags) = shape;
        if (points.Count < 2) return;

        path.MoveTo(points[0]);
        for (int i = 1; i < points.Count; i++)
        {
            if (flags is not null && i + 1 < points.Count && flags.Length == points.Count
                && flags[i] == Handle && flags[i + 1] == Handle)
            {
                path.CubicTo(points[i], points[i + 1], i + 2 < points.Count ? points[i + 2] : points[0]);
                i += 2;
            }
            else
            {
                path.LineTo(points[i]);
            }
        }

        if (closes) path.Close();
    }

    private static Line ReadLine(ref Cursor data)
    {
        Cursor line = data.Record(out int version);

        // Nothing, solid, dashed.
        int style = line.UInt16();
        double width = Math.Max(0, line.Int32());
        List<double>? dashes = null;

        if (version >= 2 && style == 2)
        {
            (int dashCount, double dash) = (Math.Min((int)line.UInt16(), 8), line.Int32());
            (int dotCount, double dot) = (Math.Min((int)line.UInt16(), 8), line.Int32());
            double gap = line.Int32();
            dashes = [];
            for (int i = 0; i < dashCount && dash > 0 && gap > 0; i++) dashes.AddRange([dash, gap]);
            for (int i = 0; i < dotCount && dot > 0 && gap > 0; i++) dashes.AddRange([dot, gap]);
        }

        return line.Failed ? default : new Line(style == 0, width, dashes);
    }

    private static Colour ReadColour(ref Cursor data) => Colour.FromRgb(data.UInt32() & 0xFFFFFF);

    /// <summary>A length no file can overflow the layout's arithmetic with.</summary>
    private static Length Emu(double emu)
        => Length.FromEmu((long)Math.Round(Math.Clamp(double.IsNaN(emu) ? 0 : emu, -1e13, 1e13)));

    private readonly record struct Map(double X, double Y, double ScaleX, double ScaleY);

    private readonly record struct Line(bool IsNothing, double Width, List<double>? Dashes);

    private sealed record Saved(
        int What, Map Map, MetafilePen Pen, MetafileBrush Brush, MetafileFont Font, Colour TextColour,
        TextAlignment Alignment, MetafileClip Clip);

    /// <summary>
    /// Reads little-endian values, and nought once the bytes have run out, after which it has failed.
    /// </summary>
    private ref struct Cursor(ReadOnlySpan<byte> bytes)
    {
        private ReadOnlySpan<byte> _left = bytes;

        public bool Failed { get; private set; }

        public readonly ReadOnlySpan<byte> Rest => _left;

        public readonly bool Holds(int count, int each) => !Failed && count >= 0 && (long)count * each <= _left.Length;

        public byte Byte() => Take(1) is [var value] ? value : (byte)0;

        public ushort UInt16() => Take(2) is { Length: 2 } two ? BinaryPrimitives.ReadUInt16LittleEndian(two) : (ushort)0;

        public short Int16() => (short)UInt16();

        public uint UInt32() => Take(4) is { Length: 4 } four ? BinaryPrimitives.ReadUInt32LittleEndian(four) : 0;

        public int Int32() => (int)UInt32();

        public byte[] Bytes(int count) => Take(count).ToArray();

        /// <summary>A length and bytes of the writer's own code page.</summary>
        public string ByteText() => Encoding.Latin1.GetString(Take(UInt16()));

        /// <summary>A length and UTF-16.</summary>
        public string WideText() => Encoding.Unicode.GetString(Take(UInt16() * 2));

        /// <summary>A length in four bytes and UTF-16.</summary>
        public string LongWideText()
            => UInt32() is var length and <= int.MaxValue / 2 ? Encoding.Unicode.GetString(Take((int)length * 2)) : Fail();

        private string Fail()
        {
            Failed = true;
            return string.Empty;
        }

        /// <summary>What a record holds, after the version and the length it starts with.</summary>
        public Cursor Record(out int version)
        {
            version = UInt16();
            uint length = UInt32();
            if (length > (uint)_left.Length)
            {
                Failed = true;
                return new Cursor([]) { Failed = true };
            }

            return new Cursor(Take((int)length));
        }

        private ReadOnlySpan<byte> Take(int count)
        {
            if (Failed || count < 0 || count > _left.Length)
            {
                Failed = true;
                return [];
            }

            ReadOnlySpan<byte> taken = _left[..count];
            _left = _left[count..];
            return taken;
        }
    }
}
