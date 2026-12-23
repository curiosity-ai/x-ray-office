using System.Globalization;
using System.Xml.Linq;
using XRay.Office.Core.Formats;
using XRay.Office.Containers;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.OpenDocument;
using XRay.Office.Vector;

namespace XRay.Office.Presentations.OpenDocument;

/// <summary>
/// ODF's named fill and line definitions — <c>draw:gradient</c>, <c>draw:hatch</c>,
/// <c>draw:opacity</c>, <c>draw:fill-image</c>, <c>draw:stroke-dash</c> and <c>draw:marker</c> —
/// indexed by the name a graphic style refers to them by.
/// </summary>
/// <remarks>
/// <para>
/// A gradient in ODF is not on the shape and not in its style either: the style says
/// <c>draw:fill-gradient-name="LinearRedBlue"</c> and a sibling of <c>office:styles</c> called
/// <c>draw:gradient</c> carries the colours. That indirection is why this is a separate index
/// rather than another property lookup — <c>OdfStyles</c> resolves <c>style:style</c>
/// elements through their parent chain, and these are not styles at all.
/// </para>
/// <para>
/// <b>Indexed under both names.</b> A definition may carry a <c>draw:display-name</c> as well as
/// a <c>draw:name</c>, and when it does LibreOffice registers the display name as the one a
/// style refers to (<c>xmloff/source/style/GradientStyle.cxx:147-152</c>). Real files reference
/// either, so both are keys and the internal name never shadows a display name that another
/// definition already claimed.
/// </para>
/// </remarks>
internal sealed class OdpFills
{
    private readonly Dictionary<string, XElement> _gradients = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _images = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _hatches = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _opacities = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _dashes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _markers = new(StringComparer.Ordinal);
    private readonly OdfFile _file;

    /// <summary>Indexes every fill definition the document declares.</summary>
    /// <param name="file">The open document.</param>
    public OdpFills(OdfFile file)
    {
        _file = file;

        foreach (XElement? root in (XElement?[])[file.StylesRoot, file.ContentRoot])
        {
            if (root is null) continue;

            foreach (XElement container in root.Elements(XName.Get("styles", OdfNamespaces.Office)))
            {
                foreach (XElement definition in container.Elements())
                {
                    if (definition.Name.NamespaceName != OdfNamespaces.Draw) continue;

                    Dictionary<string, XElement>? index = definition.Name.LocalName switch
                    {
                        "gradient" => _gradients,
                        "fill-image" => _images,
                        "hatch" => _hatches,
                        "opacity" => _opacities,
                        "stroke-dash" => _dashes,
                        "marker" => _markers,
                        _ => null,
                    };

                    if (index is null) continue;

                    Register(index, Attribute(definition, OdfNamespaces.Draw, "name"), definition);
                    Register(index, Attribute(definition, OdfNamespaces.Draw, "display-name"), definition);
                }
            }
        }
    }

    /// <summary>The <c>draw:gradient</c> a style names, read, or null when there is none.</summary>
    /// <param name="name">The value of <c>draw:fill-gradient-name</c>.</param>
    public OdpGradient? Gradient(string? name)
    {
        if (name is null || !_gradients.TryGetValue(name, out XElement? element)) return null;

        Colour start = Colour(element, "start-color", Core.Graphics.Colour.Black);
        Colour end = Colour(element, "end-color", Core.Graphics.Colour.White);

        return new OdpGradient(
            Attribute(element, OdfNamespaces.Draw, "style") ?? "linear",
            Intense(start, Percentage(Attribute(element, OdfNamespaces.Draw, "start-intensity"))),
            Intense(end, Percentage(Attribute(element, OdfNamespaces.Draw, "end-intensity"))),
            Angle(Attribute(element, OdfNamespaces.Draw, "angle")),
            Math.Clamp(Percentage(Attribute(element, OdfNamespaces.Draw, "border")) ?? 0, 0, 1),
            Percentage(Attribute(element, OdfNamespaces.Draw, "cx")) ?? 0.5,
            Percentage(Attribute(element, OdfNamespaces.Draw, "cy")) ?? 0.5)
        {
            Stops = Stops(element),
        };
    }

    /// <summary>
    /// The colours of a gradient of more than two: <c>loext:gradient-stop</c>, which replace the
    /// start and the end colour (<c>XMLGradientStopContext</c>,
    /// <c>xmloff/source/style/GradientStyle.cxx</c>:159-215). Null when there are none.
    /// </summary>
    private static List<GradientStop>? Stops(XElement element)
    {
        List<GradientStop> stops = [];
        foreach (XElement stop in element.Elements(XName.Get("gradient-stop", OdfNamespaces.LoExt)))
        {
            if (Percentage(Attribute(stop, OdfNamespaces.SvgCompatible, "offset")) is { } offset
                && Attribute(stop, OdfNamespaces.LoExt, "color-type") == "rgb"
                && OdfValue.ParseColour(Attribute(stop, OdfNamespaces.LoExt, "color-value")) is { } colour)
            {
                stops.Add(new GradientStop(Math.Clamp(offset, 0, 1), colour));
            }
        }

        return stops.Count < 2 ? null : [.. stops.OrderBy(stop => stop.Offset)];
    }

    /// <summary>The <c>draw:hatch</c> a style names, or null when there is none.</summary>
    /// <param name="name">The value of <c>draw:fill-hatch-name</c>.</param>
    /// <param name="background">What to paint beneath the lines, if anything.</param>
    public HatchPaint? Hatch(string? name, Colour? background)
    {
        if (name is null || !_hatches.TryGetValue(name, out XElement? element)) return null;

        return new HatchPaint(
            Colour(element, "color", Core.Graphics.Colour.Black),
            Attribute(element, OdfNamespaces.Draw, "style") switch
            {
                "double" => HatchKind.TwoWay,
                "triple" => HatchKind.ThreeWay,
                _ => HatchKind.OneWay,
            },
            OdfValue.ParseLength(Attribute(element, OdfNamespaces.Draw, "distance")) ?? Length.Zero,
            Angle(Attribute(element, OdfNamespaces.Draw, "rotation"), bareIsTenths: true),
            background);
    }

    /// <summary>
    /// A colour run through the <c>draw:opacity</c> a style names, or null when there is none.
    /// </summary>
    /// <remarks>
    /// An opacity gradient is a gradient whose two ends are percentages, so one laid over a plain
    /// colour is an ordinary gradient from that colour to itself with an alpha at each end.
    /// </remarks>
    /// <param name="name">The value of <c>draw:opacity-name</c>.</param>
    /// <param name="colour">The fill's own colour.</param>
    public OdpGradient? Opacity(string? name, Colour colour)
    {
        if (name is null || !_opacities.TryGetValue(name, out XElement? element)) return null;

        return new OdpGradient(
            Attribute(element, OdfNamespaces.Draw, "style") ?? "linear",
            colour.WithAlpha(Alpha("start")),
            colour.WithAlpha(Alpha("end")),
            Angle(Attribute(element, OdfNamespaces.Draw, "angle")),
            Math.Clamp(Percentage(Attribute(element, OdfNamespaces.Draw, "border")) ?? 0, 0, 1),
            Percentage(Attribute(element, OdfNamespaces.Draw, "cx")) ?? 0.5,
            Percentage(Attribute(element, OdfNamespaces.Draw, "cy")) ?? 0.5);

        byte Alpha(string end) => (byte)Math.Round(255 * Math.Clamp(
            Percentage(Attribute(element, OdfNamespaces.Draw, end)) ?? 1, 0, 1));
    }

    /// <summary>
    /// The dash pattern of the <c>draw:stroke-dash</c> a style names, or null for a solid line.
    /// </summary>
    /// <remarks>
    /// <c>XDash::CreateDotDashArray</c> (<c>svx/source/xoutdev/xattr.cxx</c>:503-640): the first
    /// group, then the second, each mark followed by the distance. A percentage anywhere makes the
    /// whole dash relative to the line's width, a length of nothing is a dot as long as the line is
    /// wide, and a hairline counts as 0.27 mm so that its dashes are seen.
    /// </remarks>
    /// <param name="name">The value of <c>draw:stroke-dash</c>.</param>
    /// <param name="width">The line's width.</param>
    public IReadOnlyList<Length>? Dash(string? name, Length width)
    {
        if (name is null || !_dashes.TryGetValue(name, out XElement? element)) return null;

        (int first, double firstLength, bool firstRelative) = Group("dots1");
        (int second, double secondLength, bool secondRelative) = Group("dots2");
        if (first + second == 0) return null;

        string? stated = Attribute(element, OdfNamespaces.Draw, "distance");
        (double distance, bool distanceRelative) = stated is null ? (DefaultDistance, false) : Extent(stated);

        double line = width.Emu / (double)Length.EmuPerMm100;
        if (line <= 0) line = SmallestDash;

        bool relative = firstRelative || secondRelative || distanceRelative;
        List<Length> pattern = [];
        for (int index = 0; index < first; index++) Mark(firstLength);
        for (int index = 0; index < second; index++) Mark(secondLength);
        return pattern;

        void Mark(double length)
        {
            pattern.Add(Sized(length));
            pattern.Add(Sized(distance));
        }

        Length Sized(double length) => Length.FromEmu((long)Math.Round(Length.EmuPerMm100 * (
            length <= 0 ? line : relative ? length * line : Math.Max(length, SmallestDash))));

        (int Count, double Length, bool IsRelative) Group(string group)
        {
            int count = OdfValue.ParseInt(Attribute(element, OdfNamespaces.Draw, group)) ?? 0;
            (double length, bool isRelative) =
                Extent(Attribute(element, OdfNamespaces.Draw, group + "-length"));
            return (Math.Clamp(count, 0, MaxDashes), length, isRelative);
        }
    }

    // LibreOffice's own floor under a dash, and its default distance, in hundredths of a millimetre.
    private const double SmallestDash = 26.95;
    private const double DefaultDistance = 20;
    private const int MaxDashes = 64;

    private static (double Length, bool IsRelative) Extent(string? value)
        => value?.TrimEnd().EndsWith('%') == true
            ? (Percentage(value) ?? 0, true)
            : ((OdfValue.ParseLength(value)?.Emu ?? 0) / (double)Length.EmuPerMm100, false);

    /// <summary>
    /// The outline of the <c>draw:marker</c> a style names, or null when it draws none.
    /// </summary>
    /// <remarks>
    /// In the units of its own <c>svg:viewBox</c>, since only the proportions count. The one name a
    /// file may use without defining it is <c>Arrow</c>, which LibreOffice's own <c>standard</c>
    /// style refers to and a new document always holds.
    /// </remarks>
    /// <param name="name">The value of <c>draw:marker-start</c> or <c>draw:marker-end</c>.</param>
    public GraphicsPath? Marker(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;

        string? path;
        if (_markers.TryGetValue(name, out XElement? element))
        {
            if (Attribute(element, OdfNamespaces.SvgCompatible, "viewBox") is null) return null;
            path = Attribute(element, OdfNamespaces.SvgCompatible, "d");
        }
        else
        {
            path = name == "Arrow" ? "M10 0l-10 30h20z" : null;
        }

        return path is null
            ? null
            : OdfSvgPath.Parse(path, AffineTransform.Scale(Length.EmuPerMm100, Length.EmuPerMm100));
    }

    /// <summary>
    /// The picture a <c>draw:fill-image</c> holds, still encoded, or null when it resolves to
    /// nothing.
    /// </summary>
    /// <param name="name">The value of <c>draw:fill-image-name</c>.</param>
    public RasterImage? Image(string? name)
        => name is not null && _images.TryGetValue(name, out XElement? element)
            ? Picture(element)
            : null;

    /// <summary>
    /// The picture an element carries, whether inline or as a package part.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Both spellings appear on the same elements — <c>draw:image</c> and
    /// <c>draw:fill-image</c> — and which one a file uses is decided by its physical form
    /// rather than by anything about the picture: a flat <c>.fodp</c> has nowhere to put a
    /// package part and inlines base64, while a zipped <c>.odp</c> writes
    /// <c>xlink:href="Pictures/…"</c>. A reader that knows only one loses every picture in half
    /// the documents it is given.
    /// </para>
    /// <para>
    /// Nothing here decodes. The bytes go on as <see cref="RasterImage.Encoded"/> and whichever
    /// backend wants pixels decodes them, which is what keeps this library free of a dependency
    /// on the rasteriser.
    /// </para>
    /// </remarks>
    /// <param name="element">A <c>draw:image</c> or <c>draw:fill-image</c>.</param>
    public RasterImage? Picture(XElement? element) => Bytes(element) is { } found
        ? RasterImage.Encoded(found.Bytes, found.MediaType)
        : null;

    /// <summary>
    /// The same picture, but told apart into a raster and a vector.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Separate from <see cref="Picture"/> because the two callers want different things. A
    /// <c>draw:fill-image</c> becomes a <c>BitmapPaint</c>, which tiles pixels and has no form
    /// for a display list; a <c>draw:image</c> inside a <c>draw:frame</c> is a picture placed
    /// once, and that one can be a metafile. Giving the fill path a vector it cannot use would
    /// lose the fill altogether.
    /// </para>
    /// <para>
    /// <b>Sniffed rather than believed.</b> <c>draw:mime-type</c> is right far more often in ODF
    /// than a DOCX part name is, and it is still only a claim; the bytes are what
    /// <c>VectorImages.For</c> reads.
    /// </para>
    /// </remarks>
    /// <param name="element">A <c>draw:image</c>.</param>
    public (RasterImage? Raster, Lazy<VectorImage>? Vector, bool IsInline) Drawable(XElement? element)
    {
        if (Bytes(element) is not { } found) return default;

        ReadOnlyMemory<byte> bytes = found.Bytes;

        // A placed PDF page has the picture LibreOffice made of it as the frame's next image.
        if (bytes.Span.StartsWith("%PDF"u8)) return default;

        return VectorImages.For(bytes.Span) is not null
            ? (null, new Lazy<VectorImage>(() => VectorImages.Decode(bytes)), found.IsInline)
            : (RasterImage.Encoded(bytes, found.MediaType), null, found.IsInline);
    }

    /// <summary>The bytes an element names, inline or as a package part, with its declared type.</summary>
    private (ReadOnlyMemory<byte> Bytes, string? MediaType, bool IsInline)? Bytes(XElement? element)
    {
        if (element is null) return null;

        XElement? inline = element.Element(XName.Get("binary-data", OdfNamespaces.Office));
        if (inline is not null)
        {
            try
            {
                byte[] bytes = Base64Text.Decode(inline.Value);
                return bytes.Length == 0
                    ? null
                    : (bytes, Attribute(element, OdfNamespaces.Draw, "mime-type"), true);
            }
            catch (FormatException)
            {
                // A picture whose base64 will not decode is a defect in one shape, not a reason
                // to fail the slide around it.
                return null;
            }
        }

        if (PartName(Attribute(element, OdfNamespaces.XLink, "href")) is not { } part) return null;
        using Stream? content = _file.OpenPart(part);
        if (content is null) return null;

        byte[] read = PartBytes.ReadAll(content);

        return read.Length == 0
            ? null
            : (read, _file.Package?.GetPart(part)?.MediaType, false);
    }

    /// <summary>
    /// An ODF percentage as a fraction of one, or null when it is absent or unreadable.
    /// </summary>
    public static double? Percentage(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;

        ReadOnlySpan<char> text = value.AsSpan().Trim();
        bool percent = text.Length > 0 && text[^1] == '%';
        if (percent) text = text[..^1];

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
            ? (percent ? parsed / 100.0 : parsed)
            : null;
    }

    private static void Register(Dictionary<string, XElement> index, string? name, XElement element)
    {
        if (!string.IsNullOrEmpty(name)) index.TryAdd(name, element);
    }

    private static Colour Colour(XElement element, string name, Colour whenAbsent)
        => OdfValue.ParseColour(Attribute(element, OdfNamespaces.Draw, name)) ?? whenAbsent;

    /// <summary>
    /// A colour scaled towards black by an intensity percentage.
    /// </summary>
    /// <remarks>
    /// <c>draw:start-intensity</c> and <c>draw:end-intensity</c> are a dimmer on the stop, which
    /// LibreOffice folds into the colour before the gradient is drawn
    /// (<c>BGradient::tryToApplyStartEndIntensity</c>). A hundred per cent, which is what every
    /// file LibreOffice writes states, leaves the colour alone.
    /// </remarks>
    private static Colour Intense(Colour colour, double? intensity)
    {
        if (intensity is not { } factor || factor >= 1) return colour;

        double clamped = Math.Clamp(factor, 0, 1);
        return new Colour(
            (byte)Math.Round(colour.R * clamped),
            (byte)Math.Round(colour.G * clamped),
            (byte)Math.Round(colour.B * clamped),
            colour.A);
    }

    /// <summary>
    /// A <c>draw:angle</c> in radians.
    /// </summary>
    /// <remarks>
    /// <b>A bare number means two different things depending on the document's version.</b> ODF
    /// 1.1 left the unit undefined and OpenOffice wrote tenths of a degree; ODF 1.2 says degrees
    /// and LibreOffice now writes the unit outright. <c>Converter::convert10thDegAngle</c>
    /// (<c>sax/source/tools/converter.cxx:878</c>) resolves it exactly this way, and reading a
    /// 1.3 document the old way turns 90 degrees into 9 and lays every gradient down a different
    /// axis.
    /// </remarks>
    /// <param name="value">The attribute as written.</param>
    /// <param name="bareIsTenths">
    /// A hatch's angle, whose bare number is tenths of a degree in every version
    /// (<c>xmloff/source/style/HatchStyle.cxx</c>:102).
    /// </param>
    private double Angle(string? value, bool bareIsTenths = false)
    {
        if (string.IsNullOrWhiteSpace(value)) return 0;

        ReadOnlySpan<char> text = value.AsSpan().Trim();
        double scale = 1;

        if (text.EndsWith("deg", StringComparison.Ordinal)) text = text[..^3];
        else if (text.EndsWith("grad", StringComparison.Ordinal)) { text = text[..^4]; scale = 0.9; }
        else if (text.EndsWith("rad", StringComparison.Ordinal)) { text = text[..^3]; scale = 180 / Math.PI; }
        else if (bareIsTenths || !IsAtLeastOdf12) scale = 0.1;

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
            return 0;

        return parsed * scale * Math.PI / 180.0;
    }

    private bool IsAtLeastOdf12
        => _file.Version is not { } version
           || !double.TryParse(version, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
           || number >= 1.2;

    private static string? Attribute(XElement? element, string ns, string name)
        => element?.Attribute(XName.Get(name, ns))?.Value;

    /// <summary>
    /// An <c>xlink:href</c> as a package part name, or null when it points outside the package.
    /// </summary>
    /// <remarks>
    /// Anything with a scheme is external and is never fetched: extraction must make no network
    /// requests, and following one on untrusted input is a server-side request forgery.
    /// </remarks>
    private static string? PartName(string? href)
    {
        if (string.IsNullOrWhiteSpace(href)) return null;

        string trimmed = href.Trim();
        if (trimmed.Contains("://", StringComparison.Ordinal)
            || trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (trimmed.StartsWith("./", StringComparison.Ordinal)) trimmed = trimmed[2..];
        return trimmed.Length == 0 ? null : trimmed;
    }
}

/// <summary>
/// A <c>draw:gradient</c> as the file states it, before any shape is known.
/// </summary>
/// <param name="Style">
/// <c>draw:style</c>: <c>linear</c>, <c>axial</c>, <c>radial</c>, <c>ellipsoid</c>,
/// <c>square</c> or <c>rectangular</c>.
/// </param>
/// <param name="StartColour">
/// <c>draw:start-color</c>, with its intensity applied. <b>For every style but linear and axial
/// this is the colour of the outer edge, not of the centre.</b>
/// </param>
/// <param name="EndColour"><c>draw:end-color</c>, with its intensity applied.</param>
/// <param name="Angle"><c>draw:angle</c> in radians, anticlockwise as ODF measures it.</param>
/// <param name="Border"><c>draw:border</c> as a fraction of the ramp held at its first colour.</param>
/// <param name="CentreX"><c>draw:cx</c> as a fraction of the shape's width.</param>
/// <param name="CentreY"><c>draw:cy</c> as a fraction of its height.</param>
internal readonly record struct OdpGradient(
    string Style,
    Colour StartColour,
    Colour EndColour,
    double Angle,
    double Border,
    double CentreX,
    double CentreY)
{
    /// <summary>The colours of a gradient of more than two, from its start; null for an ordinary one.</summary>
    public IReadOnlyList<GradientStop>? Stops { get; init; }

    /// <summary>Every colour the gradient passes through, from its start to its end.</summary>
    public IReadOnlyList<GradientStop> Ramp
        => Stops ?? [new GradientStop(0, StartColour), new GradientStop(1, EndColour)];

    /// <summary>The same gradient with every colour let through by a share.</summary>
    public OdpGradient Faded(double opacity)
    {
        Colour Fade(Colour colour) => colour.WithAlpha((byte)Math.Round(colour.A * opacity));

        return opacity >= 1 ? this : this with
        {
            StartColour = Fade(StartColour),
            EndColour = Fade(EndColour),
            Stops = Stops?.Select(stop => stop with { Colour = Fade(stop.Colour) }).ToArray(),
        };
    }

    /// <summary>This gradient's colours under another one's opacity.</summary>
    /// <remarks>
    /// Exact when both run the same way, and close when they nearly do. Otherwise the two would have to be multiplied
    /// point by point, which no paint here can say, so the opacity is taken evenly.
    /// </remarks>
    public OdpGradient Under(OdpGradient opacity)
    {
        double apart = Math.Abs(Math.IEEERemainder(Angle - opacity.Angle, 2 * Math.PI));
        if (Style != opacity.Style || Border != opacity.Border || apart > Math.PI / 8)
            return Faded((opacity.StartColour.A + opacity.EndColour.A) / 510.0);

        double from = opacity.StartColour.A, to = opacity.EndColour.A;
        GradientStop[] stops =
        [
            .. Ramp.Select(stop => stop with
            {
                Colour = stop.Colour.WithAlpha((byte)Math.Round(from + ((to - from) * stop.Offset))),
            }),
        ];

        return this with { StartColour = stops[0].Colour, EndColour = stops[^1].Colour, Stops = stops };
    }
}
