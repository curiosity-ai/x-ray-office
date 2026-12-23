using System.Globalization;
using System.Xml.Linq;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.OpenDocument;
using XRay.Office.OpenDocument.Styles;
using XRay.Office.Presentations.Layout;
using XRay.Office.Text.Fonts;
using XRay.Office.Text.Layout;
using Length = XRay.Office.Core.Units.Length;

namespace XRay.Office.Presentations.OpenDocument;

/// <summary>
/// The shapes a slide and a drawing share but that are drawn from coordinates rather than from a
/// box (paths, lines, connectors, dimension lines, captions), and what a drawing does differently
/// from a slide: its built-in style, its layers, the size and the text of its shapes.
/// </summary>
/// <remarks>
/// Everything here is in hundredths of a millimetre where LibreOffice's own arithmetic is, and
/// becomes a <see cref="Length"/> where a path is written.
/// </remarks>
internal sealed partial class OdpSlideLayout
{
    private static readonly XName Scene = XName.Get("scene", OdfNamespaces.Dr3d);

    // One unit of a path that states no size is a hundredth of a millimetre.
    private static readonly AffineTransform Mm100 =
        AffineTransform.Scale(Length.EmuPerMm100, Length.EmuPerMm100);

    // Wider than any page: the paper of a text that never wraps (`Size(1000000, 1000000)`).
    private static readonly Length Unlimited = Length.FromMm100(1_000_000);

    private readonly bool _isDrawing;
    private readonly HashSet<string> _hiddenLayers;

    // What a connector on the current page can be fastened to, by its id.
    private IReadOnlyList<XElement> _pageRoots = [];
    private Dictionary<string, (XElement Element, AffineTransform Space)>? _named;

    // -----------------------------------------------------------------------------------------
    // Styles
    // -----------------------------------------------------------------------------------------

    /// <summary>
    /// Gives a drawing the <c>standard</c> graphic style when its file has none.
    /// </summary>
    /// <remarks>
    /// Draw creates its default styles before it reads a file
    /// (<c>SdDrawDocument::CreateLayoutTemplates</c>, <c>sd/source/core/stlpool.cxx</c>), so a
    /// hand-written drawing whose shapes state little is drawn in this one: a green fill with a
    /// darker outline, its text in Liberation Sans at 18 pt.
    /// </remarks>
    private static void AddStandardStyle(OdfFile file)
    {
        if (file.Styles.FindNamed("standard", OdfStyleFamily.Graphic) is not null) return;

        static XAttribute At(string ns, string name, string value) => new(XName.Get(name, ns), value);

        file.Styles.AddContainer(new XElement(
            XName.Get("styles", OdfNamespaces.Office),
            new XElement(
                XName.Get("style", OdfNamespaces.Style),
                At(OdfNamespaces.Style, "name", "standard"),
                At(OdfNamespaces.Style, "family", "graphic"),
                new XElement(
                    XName.Get("graphic-properties", OdfNamespaces.Style),
                    At(OdfNamespaces.Draw, "stroke", "solid"),
                    At(OdfNamespaces.SvgCompatible, "stroke-width", "0.106cm"),
                    At(OdfNamespaces.SvgCompatible, "stroke-color", "#127a02"),
                    At(OdfNamespaces.Draw, "fill", "solid"),
                    At(OdfNamespaces.Draw, "fill-color", "#18a303"),
                    At(OdfNamespaces.Draw, "textarea-horizontal-align", "justify"),
                    At(OdfNamespaces.FoCompatible, "wrap-option", "wrap"),
                    At(OdfNamespaces.FoCompatible, "padding-top", "0.125cm"),
                    At(OdfNamespaces.FoCompatible, "padding-bottom", "0.125cm"),
                    At(OdfNamespaces.FoCompatible, "padding-left", "0.25cm"),
                    At(OdfNamespaces.FoCompatible, "padding-right", "0.25cm")),
                new XElement(
                    XName.Get("text-properties", OdfNamespaces.Style),
                    At(OdfNamespaces.FoCompatible, "font-family", "Liberation Sans"),
                    At(OdfNamespaces.FoCompatible, "font-size", "18pt")))));
    }

    /// <summary>The styles a drawing's shape takes its lines, fill and box from.</summary>
    /// <remarks>
    /// Every new shape of a drawing starts in <c>standard</c>, so a shape that names no style, or
    /// an automatic one without a parent, still has it behind.
    /// </remarks>
    private List<OdfStyleReference> DrawingStyle(XElement element)
    {
        string? name = Attribute(element, OdfNamespaces.Draw, "style-name")
            ?? Attribute(element, OdfNamespaces.Presentation, "style-name");
        OdfStyle? style = _file.Styles.Find(name, OdfStyleFamily.Graphic);
        OdfStyleReference standard = new("standard", OdfStyleFamily.Graphic);

        if (style is null) return [standard];

        OdfStyleReference own = new(name, OdfStyleFamily.Graphic);
        return IsParentless(style) ? [standard, own] : [own];
    }

    private bool IsParentless(OdfStyle style)
        => style.Source == OdfStyleSource.Automatic
           && _file.Styles.FindNamed(style.ParentStyleName, OdfStyleFamily.Graphic) is null;

    /// <summary>The styles a drawing's shape takes its characters and paragraphs from.</summary>
    /// <remarks>
    /// The named style only. Text properties an <em>automatic</em> graphic style states are not
    /// applied: the text's own automatic styles carry them, and LibreOffice reads those instead.
    /// </remarks>
    private List<OdfStyleReference> DrawingTextStyle(XElement element)
    {
        string? name = Attribute(element, OdfNamespaces.Draw, "style-name");
        OdfStyle? style = _file.Styles.Find(name, OdfStyleFamily.Graphic);

        string named = style is null || IsParentless(style) ? "standard"
            : style.Source == OdfStyleSource.Automatic ? style.ParentStyleName!
            : style.Name;

        return [new(named, OdfStyleFamily.Graphic), TextStyle(element)];
    }

    // -----------------------------------------------------------------------------------------
    // Layers
    // -----------------------------------------------------------------------------------------

    /// <summary>The layers whose shapes are not printed.</summary>
    /// <remarks>
    /// <c>draw:display</c> on the layer itself. An export draws what is both visible and
    /// printable, so of <c>always</c>, <c>screen</c>, <c>printer</c> and <c>none</c> only the
    /// first is drawn. A layer that states none, as every layer did before LibreOffice 6.2, has
    /// its two flags in the view settings, one bit a layer in the order they are listed.
    /// </remarks>
    private static HashSet<string> HiddenLayers(OdfFile file)
    {
        HashSet<string> hidden = new(StringComparer.Ordinal);
        byte[]? visible = Bits("VisibleLayers"), printable = Bits("PrintableLayers");
        int index = 0;

        // A flat file is its own styles and content, and a layer counted twice has no flag.
        foreach (XElement? root in ((XElement?[])[file.StylesRoot, file.ContentRoot]).Distinct())
        {
            if (root is null) continue;

            foreach (XElement layer in root
                         .Elements(XName.Get("master-styles", OdfNamespaces.Office))
                         .Elements(XName.Get("layer-set", OdfNamespaces.Draw))
                         .Elements(XName.Get("layer", OdfNamespaces.Draw)))
            {
                bool isDrawn = Attribute(layer, OdfNamespaces.Draw, "display") is { } display
                    ? display == "always"
                    : IsSet(visible, index) && IsSet(printable, index);
                index++;

                if (!isDrawn && Attribute(layer, OdfNamespaces.Draw, "name") is { } name) hidden.Add(name);
            }
        }

        return hidden;

        static bool IsSet(byte[]? bits, int index)
            => bits is null || index / 8 >= bits.Length || (bits[index / 8] & (1 << (index % 8))) != 0;

        byte[]? Bits(string name)
        {
            string? text = file.Settings?.Descendants()
                .FirstOrDefault(item => item.Name.LocalName == "config-item"
                    && item.Attributes().Any(a => a.Name.LocalName == "name" && a.Value == name))?.Value;
            if (string.IsNullOrWhiteSpace(text)) return null;

            try
            {
                return Convert.FromBase64String(text.Trim());
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }

    private bool IsOnHiddenLayer(XElement element)
        => _hiddenLayers.Count > 0
           && Attribute(element, OdfNamespaces.Draw, "layer") is { } layer
           && _hiddenLayers.Contains(layer);

    // -----------------------------------------------------------------------------------------
    // Rectangles and ellipses
    // -----------------------------------------------------------------------------------------

    private static bool IsRound(XElement element) => element.Name.LocalName is "ellipse" or "circle";

    private static bool IsOpenArc(XElement element)
        => IsRound(element) && Attribute(element, OdfNamespaces.Draw, "kind") == "arc";

    /// <summary>A rounded <c>draw:rect</c>, or a part of an ellipse; null for the plain shape.</summary>
    private static GraphicsPath? Primitive(XElement element, DocSize size)
    {
        if (element.Name.LocalName is "rect" or "caption")
        {
            Length corner = Measure(element, OdfNamespaces.Draw, "corner-radius");
            Length across = Longest(corner, Measure(element, OdfNamespaces.SvgCompatible, "rx"));
            Length down = Longest(corner, Measure(element, OdfNamespaces.SvgCompatible, "ry"));
            return across <= Length.Zero || down <= Length.Zero ? null : Rounded(size, across, down);
        }

        string? kind = Attribute(element, OdfNamespaces.Draw, "kind");
        if (!IsRound(element) || kind is not ("section" or "cut" or "arc")) return null;

        double start = Degrees("start-angle"), sweep = Degrees("end-angle") - start;
        while (sweep <= 0) sweep += 360;

        double rx = size.Width.Emu / 2.0, ry = size.Height.Emu / 2.0;
        DocPoint At(double degrees, double along = 0)
        {
            // Anticlockwise from the right; `along` is the distance along the tangent in radii.
            (double sin, double cos) = Math.SinCos(degrees * Math.PI / 180);
            return new DocPoint(
                Length.FromEmu((long)Math.Round(rx + (rx * (cos - (along * sin))))),
                Length.FromEmu((long)Math.Round(ry - (ry * (sin + (along * cos))))));
        }

        // Drawn from the end angle back to the start, which is the way LibreOffice's runs and so
        // decides which end of an arc an arrowhead is on.
        GraphicsPath path = new GraphicsPath().MoveTo(At(start + sweep));
        int pieces = Math.Max(1, (int)Math.Ceiling(sweep / 90));
        double step = sweep / pieces;
        double handle = 4.0 / 3.0 * Math.Tan(step * Math.PI / 720);
        for (int piece = 0; piece < pieces; piece++)
        {
            double from = start + sweep - (piece * step), to = from - step;
            path.CubicTo(At(from, -handle), At(to, handle), At(to));
        }

        if (kind == "section")
            path.LineTo(new DocPoint(size.Width / 2, size.Height / 2));
        return kind == "arc" ? path : path.Close();

        double Degrees(string name)
            => OdfValue.ParseDouble(Attribute(element, OdfNamespaces.Draw, name)) ?? 0;
    }

    private static Length Longest(Length a, Length b) => a > b ? a : b;

    private static GraphicsPath Rounded(DocSize size, Length across, Length down)
    {
        Length x = across > size.Width / 2 ? size.Width / 2 : across;
        Length y = down > size.Height / 2 ? size.Height / 2 : down;
        const double Rest = 1 - 0.5522847498;
        Length zero = Length.Zero, w = size.Width, h = size.Height;

        return new GraphicsPath()
            .MoveTo(new(x, zero)).LineTo(new(w - x, zero))
            .CubicTo(new(w - (x * Rest), zero), new(w, y * Rest), new(w, y)).LineTo(new(w, h - y))
            .CubicTo(new(w, h - (y * Rest)), new(w - (x * Rest), h), new(w - x, h)).LineTo(new(x, h))
            .CubicTo(new(x * Rest, h), new(zero, h - (y * Rest)), new(zero, h - y)).LineTo(new(zero, y))
            .CubicTo(new(zero, y * Rest), new(x * Rest, zero), new(x, zero)).Close();
    }

    // -----------------------------------------------------------------------------------------
    // The box of a shape
    // -----------------------------------------------------------------------------------------

    /// <summary>A shape's size and place, after its text has had its say.</summary>
    /// <remarks>
    /// <para>
    /// A drawing's shape grows and shrinks to its text while the file is read
    /// (<c>SdrObjCustomShape::AdjustTextFrameWidthAndHeight</c>,
    /// <c>svx/source/svdraw/svdoashp.cxx</c>), and a <c>draw:custom-shape</c> does so unless told
    /// not to: <c>draw:auto-grow-height</c> is true when absent. Which edge stays put follows the
    /// text's own anchor, and the change is scaled by how much of the shape the text's rectangle
    /// takes, since it is that rectangle that has to fit.
    /// </para>
    /// <para>
    /// A presentation keeps the size it states. LibreOffice writes the settled one, so the two
    /// readings only part on files something else wrote.
    /// </para>
    /// </remarks>
    private (DocSize Size, AffineTransform Placement) Settled(
        XElement element,
        AffineTransform space,
        IReadOnlyList<OdfStyleReference> cascade,
        OdpRunningObjects? fields)
    {
        DocSize size = new(
            Measure(element, OdfNamespaces.SvgCompatible, "width"),
            Measure(element, OdfNamespaces.SvgCompatible, "height"));
        AffineTransform placement = Placement(element);

        if (IsRound(element) && size.IsEmpty)
        {
            Length radius = Measure(element, OdfNamespaces.SvgCompatible, "r");
            Length rx = Longest(radius, Measure(element, OdfNamespaces.SvgCompatible, "rx"));
            Length ry = Longest(radius, Measure(element, OdfNamespaces.SvgCompatible, "ry"));
            size = new DocSize(rx * 2, ry * 2);
            placement = AffineTransform.Concat(
                AffineTransform.Translation(
                    (Measure(element, OdfNamespaces.SvgCompatible, "cx") - rx).Emu,
                    (Measure(element, OdfNamespaces.SvgCompatible, "cy") - ry).Emu),
                placement);
        }

        if (_isDrawing && size.Width > Length.Zero && Grown(element, size, cascade, fields) is { } height)
        {
            double share = OdfTextAnchor(cascade) switch
            {
                TextAnchor.Middle => 0.5,
                TextAnchor.Bottom => 1,
                _ => 0,
            };
            placement = AffineTransform.Concat(
                AffineTransform.Translation(0, (size.Height - height).Emu * share), placement);
            size = size with { Height = height };
        }

        return (size, AffineTransform.Concat(placement, space));
    }

    private TextAnchor OdfTextAnchor(IReadOnlyList<OdfStyleReference> cascade)
        => Graphic(cascade, OdfNamespaces.Draw, "textarea-vertical-align").Value switch
        {
            "middle" => TextAnchor.Middle,
            "bottom" => TextAnchor.Bottom,
            _ => TextAnchor.Top,
        };

    private Length? Grown(
        XElement element,
        DocSize size,
        IReadOnlyList<OdfStyleReference> cascade,
        OdpRunningObjects? fields)
    {
        string kind = element.Name.LocalName;
        XElement? box = kind == "frame"
            ? element.Element(XName.Get("text-box", OdfNamespaces.Draw)) : null;
        if (kind != "custom-shape" && box is null) return null;

        bool? grows = Graphic(cascade, OdfNamespaces.Draw, "auto-grow-height").AsBoolean();
        bool isUnstated = size.Height <= Length.Zero;
        if (grows == false) return null;

        SlideTextBody body = Coloured(DrawingBody(element, cascade, fields), _pageColour);
        if (box is null && !body.Paragraphs.Any(paragraph => paragraph.Text.Length > 0)) return null;

        Length minimum = Longest(
            Graphic(cascade, OdfNamespaces.FoCompatible, "min-height").AsLength() ?? Length.Zero,
            box is null ? Length.Zero : Measure(box, OdfNamespaces.FoCompatible, "min-height"));

        DocRect area = new(DocPoint.Origin, size);
        if (box is null)
        {
            if (isUnstated) return null;
            XElement? geometry = element.Element(XName.Get("enhanced-geometry", OdfNamespaces.Draw));
            area = Geometry(element, geometry, size).TextRectangle;
            if (area.IsEmpty) return null;
        }

        bool wraps = box is not null || Wraps(cascade);
        Length width = wraps ? area.Width - body.Insets.Left - body.Insets.Right : Unlimited;
        Length needed = Longest(
            minimum,
            (body.Paragraphs.Count == 0
                ? Length.Zero
                : SlideTextLayout.Height(body, Longest(width, Length.FromMm100(1)), _fonts))
            + body.Insets.Top + body.Insets.Bottom);

        // A frame that says nothing grows, but starts from the height it states.
        if (box is not null) return grows is null ? Longest(needed, size.Height) : needed;

        Length change = (needed - area.Height) * ((double)size.Height.Emu / area.Height.Emu);
        Length grown = size.Height + change;
        return grown > Length.Zero ? grown : null;
    }

    private bool Wraps(IReadOnlyList<OdfStyleReference> cascade)
        => !Graphic(cascade, OdfNamespaces.FoCompatible, "wrap-option").Is("no-wrap");

    // -----------------------------------------------------------------------------------------
    // Text
    // -----------------------------------------------------------------------------------------

    private SlideTextBody DrawingBody(
        XElement element, IReadOnlyList<OdfStyleReference> cascade, OdpRunningObjects? fields)
        => OdfTextBody.Read(
            _file, Paragraphs(element), DrawingTextStyle(element), fields, boxCascade: cascade);

    /// <summary>The text of a drawing's shape.</summary>
    /// <remarks>
    /// <para>
    /// <c>SdrTextObj::impDecomposeBlockTextPrimitive</c>
    /// (<c>svx/source/svdraw/svdotextdecomposition.cxx</c>:362-600). Two things decide the width a
    /// line may take: a text frame always wraps, a custom shape when its style says so, and the
    /// text of any other shape never does. And <c>draw:textarea-horizontal-align</c> decides
    /// where the block stands: <c>justify</c> gives the lines the whole width and leaves their
    /// alignment to the paragraph, anything else shrinks the block to its widest line and places
    /// that, so that a left aligned paragraph is in the middle of a shape that says
    /// <c>center</c>.
    /// </para>
    /// <para>
    /// A block wider than its shape hangs over the side the paragraph is aligned away from, and
    /// equally over both when it is centred.
    /// </para>
    /// </remarks>
    private PlacedText? DrawingText(
        XElement element,
        DocRect rectangle,
        AffineTransform placement,
        double turn,
        IReadOnlyList<OdfStyleReference> cascade,
        OdpRunningObjects fields,
        Paint? fill)
    {
        SlideTextBody body = Coloured(
            DrawingBody(element, cascade, fields), DraftColour(fill) ?? _pageColour);
        if (body.Paragraphs.Count == 0) return null;
        body = body with { Insets = Squeezed(body.Insets, rectangle.Size) };

        if (IsStretched(cascade)) return Stretched(body, rectangle, placement);

        bool isFrame = element.Name.LocalName == "frame";
        bool wraps = isFrame
            ? Graphic(cascade, OdfNamespaces.Draw, "auto-grow-width").AsBoolean() != true
            : (element.Name.LocalName == "custom-shape" && Wraps(cascade));
        if (Graphic(cascade, OdfNamespaces.Draw, "fit-to-contour").AsBoolean() == true)
        {
            wraps = true;
            rectangle = Inside(body, rectangle, IsRound(element));
        }

        string? align = Graphic(cascade, OdfNamespaces.Draw, "textarea-horizontal-align").Value;
        bool isBlock = align is not ("left" or "center" or "right");

        if (!isBlock || !wraps)
        {
            Length available = rectangle.Width - body.Insets.Left - body.Insets.Right;
            Length widest = Widest(body, wraps ? available : Unlimited);

            if (!isBlock || widest > available)
            {
                if (isBlock)
                {
                    align = isFrame ? "left" : body.Paragraphs[0].Alignment switch
                    {
                        TextAlignment.End => "right",
                        TextAlignment.Centre => "center",
                        _ => "left",
                    };
                }

                double share = align switch { "center" => 0.5, "right" => 1, _ => 0 };
                Length left = rectangle.Left + body.Insets.Left + ((available - widest) * share);
                body = body with { Insets = body.Insets with { Left = Length.Zero, Right = Length.Zero } };
                rectangle = new DocRect(left, rectangle.Top, widest, rectangle.Height);
            }
        }

        return Placed(body, rectangle, placement, turn);
    }

    /// <summary>The box the words of a shape that fits them to its outline are wrapped in.</summary>
    /// <remarks>
    /// LibreOffice breaks each line at the outline
    /// (<c>SdrTextObj::impDecomposeContourTextPrimitive</c>). Here they keep one width, in a round
    /// shape the one at which the block comes closest to fitting it, and in any other its own.
    /// </remarks>
    private DocRect Inside(SlideTextBody body, DocRect rectangle, bool isRound)
    {
        if (!isRound || rectangle.IsEmpty) return rectangle;

        double best = 1, least = double.MaxValue;
        for (double share = 0.5; share < 1; share += 0.05)
        {
            double height = SlideTextLayout.Height(body, rectangle.Width * share, _fonts).Emu;
            double down = height / rectangle.Height.Emu;
            double reach = (share * share) + (down * down);
            if (reach < least) (best, least) = (share, reach);
        }

        return new DocRect(
            rectangle.Left + (rectangle.Width * ((1 - best) / 2)), rectangle.Top,
            rectangle.Width * best, rectangle.Height);
    }

    /// <summary>
    /// What a drawing's page background covers: the page, or what is inside its margins.
    /// </summary>
    /// <remarks>
    /// <c>draw:background-size</c>, whose <c>border</c> is what a page has that says nothing
    /// (<c>SdrPage::mbBackgroundFullSize</c>, <c>svx/source/svdraw/svdpage.cxx</c>).
    /// </remarks>
    private DocRect BackgroundArea(XElement page, OdfMasterPage? master, DocRect sheet)
    {
        foreach (string? name in (string?[])
                 [Attribute(page, OdfNamespaces.Draw, "style-name"), master?.DrawStyleName])
        {
            if (name is not null && Page(name, "background-size") is { HasValue: true } size)
            {
                if (size.Is("full")) return sheet;
                break;
            }
        }

        if (_file.Styles.FindPageLayout(master?.PageLayoutName) is not { } layout) return sheet;

        DocRect inside = sheet.Deflate(new Margins(
            Margin("margin-left"), Margin("margin-top"), Margin("margin-right"), Margin("margin-bottom")));
        return inside.IsEmpty ? sheet : inside;

        Length Margin(string name) => Property(
            layout, OdfPropertyKind.PageLayout, OdfNamespaces.FoCompatible, name).AsLength() ?? Length.Zero;
    }

    private bool IsStretched(IReadOnlyList<OdfStyleReference> cascade)
        => Graphic(cascade, OdfNamespaces.Draw, "fit-to-size").Value is "true" or "all"
           && Graphic(cascade, OdfNamespaces.Style, "shrink-to-fit").AsBoolean() != true;

    /// <summary>
    /// Text that is laid out as it stands, unwrapped, and then stretched over the shape both ways
    /// (<c>SdrTextObj::impDecomposeStretchTextPrimitive</c>,
    /// <c>svx/source/svdraw/svdotextdecomposition.cxx</c>).
    /// </summary>
    private PlacedText? Stretched(SlideTextBody body, DocRect rectangle, AffineTransform placement)
    {
        DocRect box = rectangle.Deflate(body.Insets);
        Length width = Widest(body, Unlimited);
        body = body with { Insets = Margins.Zero, Anchor = TextAnchor.Top, AutoFit = false };
        Length height = SlideTextLayout.Height(body, width, _fonts);
        if (box.IsEmpty || height <= Length.Zero) return null;

        List<PlacedGlyphRun> runs = SlideTextLayout.Place(
            body, new DocRect(DocPoint.Origin, new DocSize(width, height)), _fonts);

        return runs.Count == 0 ? null : new PlacedText(runs, AffineTransform.Concat(
            AffineTransform.Concat(
                AffineTransform.Scale(
                    (double)box.Width.Emu / width.Emu, (double)box.Height.Emu / height.Emu),
                AffineTransform.Translation(box.X.Emu, box.Y.Emu)),
            placement));
    }

    /// <summary>Insets that leave a small box nothing are cut back until they just fill it.</summary>
    /// <remarks>
    /// Each loses half the excess (<c>getTextAnchorRange</c>,
    /// <c>svx/source/sdr/primitive2d/sdrdecompositiontools.cxx</c>:114-133), which is what keeps the
    /// words of a line, whose box is a hundredth of a millimetre high, on it.
    /// </remarks>
    private static Margins Squeezed(Margins insets, DocSize size)
    {
        if (size.Width <= Length.Zero) return insets;

        Length across = (insets.Left + insets.Right - size.Width) / 2;
        Length down = (insets.Top + insets.Bottom - size.Height) / 2;
        if (across > Length.Zero)
        {
            insets = insets with
            {
                Left = Longest(insets.Left - across, Length.Zero),
                Right = Longest(insets.Right - across, Length.Zero),
            };
        }

        return down <= Length.Zero ? insets : insets with
        {
            Top = Longest(insets.Top - down, Length.Zero),
            Bottom = Longest(insets.Bottom - down, Length.Zero),
        };
    }

    /// <summary>The width of the longest line, with a twentieth of a point to spare.</summary>
    private Length Widest(SlideTextBody body, Length width)
    {
        SlideTextBody measured = body with
        {
            Insets = Margins.Zero,
            Anchor = TextAnchor.Top,
            Paragraphs = [.. body.Paragraphs.Select(p => p with { Alignment = TextAlignment.Start })],
        };

        Length widest = Length.Zero;
        DocRect area = new(DocPoint.Origin, new DocSize(Longest(width, Length.FromMm100(1)), Unlimited));
        foreach (PlacedGlyphRun placed in SlideTextLayout.Place(measured, area, _fonts))
        {
            Length end = placed.Run.Origin.X;
            foreach (PositionedGlyph glyph in placed.Run.Glyphs) end += glyph.Advance;
            widest = Longest(widest, end);
        }

        return widest + Length.FromTwips(1);
    }

    // -----------------------------------------------------------------------------------------
    // Shapes made of a line
    // -----------------------------------------------------------------------------------------

    /// <summary>Adds a shape whose line may end in arrowheads.</summary>
    private void AddLined(
        List<PlacedShape> shapes, IReadOnlyList<OdfStyleReference> cascade, PlacedShape shape)
    {
        Stroke? line = Line(cascade);
        shape = shape with { Line = line };

        if (line is null
            || Marker(cascade, "start") is var head && Marker(cascade, "end") is var tail
            && head is null && tail is null)
        {
            shapes.Add(shape);
            return;
        }

        (GraphicsPath shaft, IReadOnlyList<GraphicsPath> markers) =
            LineEnds.ApplyMarkers(shape.StrokeOutline, Marker(cascade, "start"), Marker(cascade, "end"));
        if (markers.Count == 0)
        {
            shapes.Add(shape);
            return;
        }

        // The words belong on top of the heads as well as of the line.
        PlacedText? text = shape.Text;
        shapes.Add(shape with { StrokeOutline = shaft, Text = null });

        foreach (GraphicsPath marker in markers)
        {
            shapes.Add(new PlacedShape
            {
                Name = shape.Name,
                Outline = marker,
                Bounds = DocRect.Empty,
                Fill = line.Paint,
                FillRule = FillRule.EvenOdd,
            });
        }

        if (text is not null)
        {
            shapes.Add(new PlacedShape
            {
                Name = shape.Name, Outline = new GraphicsPath(), Bounds = shape.Bounds, Text = text,
            });
        }
    }

    private LineMarker? Marker(IReadOnlyList<OdfStyleReference> cascade, string end)
        => _fills.Marker(Graphic(cascade, OdfNamespaces.Draw, "marker-" + end).Value) is not { } outline
            ? null
            : new LineMarker(
                outline,
                Graphic(cascade, OdfNamespaces.Draw, "marker-" + end + "-width").AsLength()
                    ?? Length.FromMillimetres(2),
                Graphic(cascade, OdfNamespaces.Draw, "marker-" + end + "-center").AsBoolean() == true);

    /// <summary>Adds a shape drawn from an outline that is already on the page.</summary>
    private void AddOutline(
        XElement element,
        GraphicsPath outline,
        bool isClosed,
        PlacedText? text,
        List<PlacedShape> shapes)
    {
        List<OdfStyleReference> cascade = StyleCascade(element);
        DocRect bounds = outline.Bounds();
        Paint? fill = isClosed && !bounds.IsEmpty ? Fill(cascade, bounds) : null;

        AddLined(shapes, cascade, new PlacedShape
        {
            Name = Attribute(element, OdfNamespaces.Draw, "name"),
            Outline = outline,
            FillRule = FillRule.EvenOdd,
            Bounds = bounds,
            Fill = fill,
            Text = text,
            Shadow = Shadow(cascade),
            Glow = Glow(element, cascade),
            SoftEdge = SoftEdge(element, cascade),
            TextGlow = TextGlow(cascade),
        });
    }

    /// <summary><c>draw:path</c>, <c>draw:polygon</c>, <c>draw:polyline</c> and <c>draw:line</c>.</summary>
    private void Figure(
        XElement element, AffineTransform space, OdpRunningObjects fields, List<PlacedShape> shapes)
    {
        if (Outline(element, space) is not { } figure) return;

        IReadOnlyList<OdfStyleReference> cascade = StyleCascade(element);
        DocRect box = figure.Path.Bounds();
        AffineTransform turn = AffineTransform.Identity;

        // The box of a straight line is the line itself, so its words follow it.
        if (figure.Path.Commands is
            [{ Verb: PathVerb.MoveTo, Point: var from }, { Verb: PathVerb.LineTo, Point: var to }])
        {
            double dx = (to.X - from.X).Emu, dy = (to.Y - from.Y).Emu;
            box = new DocRect(
                Length.Zero, Length.Zero,
                Length.FromEmu((long)Math.Round(Math.Sqrt((dx * dx) + (dy * dy)))), Length.FromMm100(1));
            turn = AffineTransform.Concat(
                AffineTransform.Rotation(Math.Atan2(dy, dx)),
                AffineTransform.Translation(from.X.Emu, from.Y.Emu));
        }

        AddOutline(
            element, figure.Path, figure.IsClosed,
            Text(
                element, null, box, turn, cascade, fields,
                figure.IsClosed ? Fill(cascade, figure.Path.Bounds()) : null),
            shapes);
    }

    /// <summary>The outline of a shape stated by coordinates, on the page.</summary>
    private static (GraphicsPath Path, bool IsClosed)? Outline(XElement element, AffineTransform space)
    {
        string kind = element.Name.LocalName;
        AffineTransform placement = AffineTransform.Concat(Placement(element), space);

        if (kind == "line")
        {
            return (ShapeTransform.Apply(
                placement,
                new GraphicsPath()
                    .MoveTo(Point(element, "x1", "y1")).LineTo(Point(element, "x2", "y2"))), false);
        }

        double width = Measure(element, OdfNamespaces.SvgCompatible, "width").Emu;
        double height = Measure(element, OdfNamespaces.SvgCompatible, "height").Emu;
        (double x, double y, double across, double down) = OdfSvgPath.ViewBox(
            Attribute(element, OdfNamespaces.SvgCompatible, "viewBox")) ?? (0, 0, 1000, 1000);

        // Scaled to the stated size about the view box's own corner, which stays where it is; a
        // shape that states no size, or one of nothing, is in hundredths of a millimetre.
        AffineTransform map = Mm100;
        if (width > 0 && height > 0 && across > 0 && down > 0)
        {
            double sx = width / across, sy = height / down;
            map = new AffineTransform(
                sx, 0, 0, sy,
                (x * Length.EmuPerMm100) - (x * sx), (y * Length.EmuPerMm100) - (y * sy));
        }

        map = AffineTransform.Concat(map, placement);

        GraphicsPath? path = kind == "path"
            ? OdfSvgPath.Parse(Attribute(element, OdfNamespaces.SvgCompatible, "d"), map)
            : OdfSvgPath.ParsePoints(
                Attribute(element, OdfNamespaces.Draw, "points"), map, kind == "polygon");

        return path is null || path.Commands.Count == 0
            ? null
            : (path, kind == "polygon" || (kind == "path" && IsClosed(path)));
    }

    /// <summary>Whether every subpath is closed, which is when LibreOffice fills any of them.</summary>
    private static bool IsClosed(GraphicsPath path)
        => path.Commands.Count(command => command.Verb == PathVerb.MoveTo)
           <= path.Commands.Count(command => command.Verb == PathVerb.Close);

    private static DocPoint Point(XElement element, string x, string y) => new(
        Measure(element, OdfNamespaces.SvgCompatible, x), Measure(element, OdfNamespaces.SvgCompatible, y));

    /// <summary>A rectangle with a line to what it is about.</summary>
    /// <remarks>
    /// <c>SdrCaptionObj::ImpCalcTail3</c> (<c>svx/source/svdraw/svdocapt.cxx</c>:455-489), the only
    /// kind a file can state: from the point to the nearer side's middle, with a knee a line
    /// length away from that side or half way there.
    /// </remarks>
    private void Caption(
        XElement element, AffineTransform space, OdpRunningObjects fields, List<PlacedShape> shapes)
    {
        List<OdfStyleReference> cascade = StyleCascade(element);
        DocSize size = new(
            Measure(element, OdfNamespaces.SvgCompatible, "width"),
            Measure(element, OdfNamespaces.SvgCompatible, "height"));
        AffineTransform placement = AffineTransform.Concat(Placement(element), space);

        if (Attribute(element, OdfNamespaces.Draw, "caption-point-x") is not null)
        {
            Length tipX = Measure(element, OdfNamespaces.Draw, "caption-point-x");
            Length tipY = Measure(element, OdfNamespaces.Draw, "caption-point-y");
            Length gap = Graphic(cascade, OdfNamespaces.Draw, "caption-gap").AsLength() ?? Length.Zero;
            Length reach = Graphic(cascade, OdfNamespaces.Draw, "caption-line-length").AsLength()
                ?? Length.Zero;
            bool fits = Graphic(cascade, OdfNamespaces.Draw, "caption-fit-line-length").AsBoolean() != false;
            OdfProperty escape = Graphic(cascade, OdfNamespaces.Draw, "caption-escape");
            double share = OdpFills.Percentage(escape.Value) ?? 0.5;
            string? direction =
                Graphic(cascade, OdfNamespaces.Draw, "caption-escape-direction").Value;

            Length left = -gap, right = size.Width + gap, top = -gap, bottom = size.Height + gap;
            bool isLeft = tipX < (left + right) / 2, isAbove = tipY < (top + bottom) / 2;
            DocPoint across = new(isLeft ? left : right, size.Height * share);
            DocPoint down = new(size.Width * share, isAbove ? top : bottom);
            bool isAcross = direction switch
            {
                "vertical" => false,
                "auto" => Apart(across) <= Apart(down),
                _ => true,
            };

            DocPoint exit = isAcross ? across : down;
            DocPoint knee = isAcross
                ? exit with { X = fits ? (tipX + exit.X) / 2 : isLeft ? exit.X - reach : exit.X + reach }
                : exit with { Y = fits ? (tipY + exit.Y) / 2 : isAbove ? exit.Y - reach : exit.Y + reach };

            AddOutline(
                element,
                ShapeTransform.Apply(
                    placement,
                    new GraphicsPath().MoveTo(new DocPoint(tipX, tipY)).LineTo(knee).LineTo(exit)),
                isClosed: false, text: null, shapes);

            double Apart(DocPoint point)
                => Math.Pow((point.X - tipX).Emu, 2) + Math.Pow((point.Y - tipY).Emu, 2);
        }

        Shape(element, space, fields, shapes);
    }

    // -----------------------------------------------------------------------------------------
    // Connectors
    // -----------------------------------------------------------------------------------------

    /// <summary>A <c>draw:connector</c>: the path it states, or the one it would be given.</summary>
    /// <remarks>
    /// <c>SdXMLConnectorShapeContext::startFastElement</c>
    /// (<c>xmloff/source/draw/ximpshap.cxx</c>:1934-2115). LibreOffice always writes
    /// <c>svg:d</c>, on the page in hundredths of a millimetre; a file without it, or whose path
    /// does not run between the two loose ends it states, is routed as the application would
    /// (<see cref="OdpConnectorRouting"/>).
    /// </remarks>
    private void Connector(
        XElement element, AffineTransform space, OdpRunningObjects fields, List<PlacedShape> shapes)
    {
        IReadOnlyList<OdfStyleReference> cascade = StyleCascade(element);
        AffineTransform own = Transform(element) ?? AffineTransform.Identity;
        AffineTransform toPage = AffineTransform.Concat(own, space);

        XElement? first = Fastened(element, "start-shape", out AffineTransform firstSpace);
        XElement? last = Fastened(element, "end-shape", out AffineTransform lastSpace);

        DocPoint start = ShapeTransform.Apply(toPage, Point(element, "x1", "y1"));
        DocPoint end = ShapeTransform.Apply(toPage, Point(element, "x2", "y2"));

        List<long> skew = [.. (Attribute(element, OdfNamespaces.Draw, "line-skew") ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Take(3).Select(value => Units(OdfValue.ParseLength(value) ?? Length.Zero))];

        GraphicsPath? path = OdfSvgPath.Parse(
            Attribute(element, OdfNamespaces.SvgCompatible, "d"), AffineTransform.Concat(Mm100, space));
        if (path is { Commands.Count: > 1 })
        {
            if ((first is null && !Meets(path.Commands[0].Point, start))
                || (last is null && !Meets(path.Commands[^1].Point, end)))
            {
                path = null;
            }
        }
        else
        {
            path = null;
        }

        if (path is null)
        {
            // Nothing at either end and nowhere to go: a leftover, which is dropped.
            if (first is null && last is null && start == end && skew.TrueForAll(value => value == 0)) return;

            string? type = Attribute(element, OdfNamespaces.Draw, "type");
            path = Drawn(OdpConnectorRouting.Route(
                type switch
                {
                    "lines" => OdpConnectorRouting.Kind.Bent,
                    "line" => OdpConnectorRouting.Kind.Straight,
                    "curve" => OdpConnectorRouting.Kind.Curved,
                    _ => OdpConnectorRouting.Kind.Orthogonal,
                },
                End(element, "start", first, firstSpace, start, cascade),
                End(element, "end", last, lastSpace, end, cascade),
                skew,
                ooxmlCurve: true));
            if (path is null) return;
        }

        AddOutline(
            element, path, isClosed: false,
            Text(element, null, path.Bounds(), AffineTransform.Identity, cascade, fields, fill: null), shapes);

        static bool Meets(DocPoint a, DocPoint b)
            => Math.Abs(Units(a.X) - Units(b.X)) <= 1 && Math.Abs(Units(a.Y) - Units(b.Y)) <= 1;
    }

    private static long Units(Length length)
        => (long)Math.Round(length.Emu / (double)Length.EmuPerMm100);

    private static GraphicsPath? Drawn(List<OdpConnectorRouting.Node> route)
    {
        if (route.Count < 2) return null;

        GraphicsPath path = new GraphicsPath().MoveTo(At(route[0]));
        for (int index = 1; index < route.Count; index++)
        {
            if (route[index].IsControl && index + 2 < route.Count)
            {
                path.CubicTo(At(route[index]), At(route[index + 1]), At(route[index + 2]));
                index += 2;
            }
            else
            {
                path.LineTo(At(route[index]));
            }
        }

        return path;

        static DocPoint At(OdpConnectorRouting.Node node)
            => new(Length.FromMm100(node.At.X), Length.FromMm100(node.At.Y));
    }

    private XElement? Fastened(XElement connector, string end, out AffineTransform space)
    {
        space = AffineTransform.Identity;
        if (Attribute(connector, OdfNamespaces.Draw, end) is not { } id) return null;

        if (_named is null)
        {
            _named = new(StringComparer.Ordinal);
            foreach (XElement root in _pageRoots) Collect(root, AffineTransform.Identity, 0);
        }

        if (!_named.TryGetValue(id, out (XElement Element, AffineTransform Space) found)) return null;

        space = found.Space;
        return found.Element;

        void Collect(XElement parent, AffineTransform within, int depth)
        {
            foreach (XElement child in parent.Elements())
            {
                string? own = child.Attribute(XNamespace.Xml + "id")?.Value
                    ?? Attribute(child, OdfNamespaces.Draw, "id");
                if (own is not null) _named.TryAdd(own, (child, within));

                if (depth < MaxGroupDepth && child.Name.NamespaceName == OdfNamespaces.Draw
                    && child.Name.LocalName is "g" or "a")
                {
                    Collect(child, within, depth + 1);
                }
            }
        }
    }

    /// <summary>The space a shape takes on the page, or null when it takes none.</summary>
    private DocRect? Extent(XElement element, AffineTransform space, int depth = 0)
    {
        switch (element.Name.LocalName)
        {
            case "g":
            case "a":
            {
                if (depth >= MaxGroupDepth) return null;

                DocRect? all = null;
                foreach (XElement child in element.Elements())
                {
                    if (child.Name.NamespaceName is not (OdfNamespaces.Draw or OdfNamespaces.Dr3d)
                        || Extent(child, space, depth + 1) is not { } one) continue;
                    all = all is { } so ? so.Union(one) : one;
                }

                return all;
            }

            case "path":
            case "polygon":
            case "polyline":
            case "line":
                return Outline(element, space)?.Path.Bounds();

            case "connector":
            case "measure":
                return DocRect.FromCorners(
                    ShapeTransform.Apply(space, Point(element, "x1", "y1")),
                    ShapeTransform.Apply(space, Point(element, "x2", "y2")));

            default:
            {
                (DocSize size, AffineTransform placement) =
                    Settled(element, space, StyleCascade(element), fields: null);
                return size.IsEmpty ? null : ShapeTransform.PlacedBounds(placement, size);
            }
        }
    }

    private OdpConnectorRouting.End End(
        XElement connector,
        string end,
        XElement? shape,
        AffineTransform space,
        DocPoint loose,
        IReadOnlyList<OdfStyleReference> cascade)
    {
        long across = Spacing("horizontal"), down = Spacing("vertical");

        if (shape is null || Extent(shape, space) is not { } extent)
        {
            return new OdpConnectorRouting.End(
                [(new(Units(loose.X), Units(loose.Y)), OdpConnectorRouting.Escape.All)],
                null, null, across, down);
        }

        OdpConnectorRouting.Box snap = new(
            Units(extent.Left), Units(extent.Top), Units(extent.Right), Units(extent.Bottom));
        long middleX = (snap.Left + snap.Right) / 2, middleY = (snap.Top + snap.Bottom) / 2;
        (OdpConnectorRouting.Spot, OdpConnectorRouting.Escape)[] sides =
        [
            (new(middleX, snap.Top), OdpConnectorRouting.Escape.Smart),
            (new(snap.Right, middleY), OdpConnectorRouting.Escape.Smart),
            (new(middleX, snap.Bottom), OdpConnectorRouting.Escape.Smart),
            (new(snap.Left, middleY), OdpConnectorRouting.Escape.Smart),
        ];

        // Fastened to a glue point, or to the shape as a whole, which leaves by the best side.
        string? id = Attribute(connector, OdfNamespaces.Draw, end + "-glue-point");
        IReadOnlyList<(OdpConnectorRouting.Spot, OdpConnectorRouting.Escape)> exits =
            OdfValue.ParseInt(id) is { } number && number is >= 0 and < 4 ? [sides[number]]
            : GluePoint(shape, id, snap) is { } own ? [own]
            : sides;

        long half = Line(StyleCascade(shape)) is { } line ? (Units(line.Width) + 1) / 2 : 0;
        return new OdpConnectorRouting.End(exits, snap, snap.Grown(half, half), across, down);

        long Spacing(string direction)
            => Units(Graphic(cascade, OdfNamespaces.Draw, $"{end}-line-spacing-{direction}")
                .AsLength() ?? Length.FromMillimetres(5));
    }

    /// <summary>A glue point the shape's author added (<c>SdrGluePoint::GetAbsolutePos</c>).</summary>
    private static (OdpConnectorRouting.Spot At, OdpConnectorRouting.Escape Escape)? GluePoint(
        XElement shape, string? id, OdpConnectorRouting.Box snap)
    {
        if (id is null) return null;

        XElement? point = shape.Elements(XName.Get("glue-point", OdfNamespaces.Draw))
            .FirstOrDefault(candidate => Attribute(candidate, OdfNamespaces.Draw, "id") == id);
        if (point is null) return null;

        string align = Attribute(point, OdfNamespaces.Draw, "align") ?? string.Empty;
        long x = align.Contains("left") ? snap.Left : align.Contains("right") ? snap.Right
            : (snap.Left + snap.Right) / 2;
        long y = align.Contains("top") ? snap.Top : align.Contains("bottom") ? snap.Bottom
            : (snap.Top + snap.Bottom) / 2;

        x = Math.Clamp(x + Along("x", snap.Right - snap.Left), snap.Left, snap.Right);
        y = Math.Clamp(y + Along("y", snap.Bottom - snap.Top), snap.Top, snap.Bottom);

        return (new(x, y), Attribute(point, OdfNamespaces.Draw, "escape-direction") switch
        {
            "left" => OdpConnectorRouting.Escape.Left,
            "right" => OdpConnectorRouting.Escape.Right,
            "up" => OdpConnectorRouting.Escape.Up,
            "down" => OdpConnectorRouting.Escape.Down,
            "horizontal" => OdpConnectorRouting.Escape.Horizontal,
            "vertical" => OdpConnectorRouting.Escape.Vertical,
            _ => OdpConnectorRouting.Escape.Smart,
        });

        long Along(string name, long extent)
        {
            string? stated = Attribute(point, OdfNamespaces.SvgCompatible, name);
            return stated?.TrimEnd().EndsWith('%') == true
                ? (long)Math.Round((OdpFills.Percentage(stated) ?? 0) * extent)
                : Units(OdfValue.ParseLength(stated) ?? Length.Zero);
        }
    }

    // -----------------------------------------------------------------------------------------
    // Dimension lines
    // -----------------------------------------------------------------------------------------

    /// <summary>A <c>draw:measure</c>: a dimension line, its two guides and its figure.</summary>
    /// <remarks>
    /// <c>SdrMeasurePrimitive2D::create2DDecomposition</c>
    /// (<c>svx/source/sdr/primitive2d/sdrmeasureprimitive2d.cxx</c>). Composed along the x axis,
    /// with the measured points at 0 and at the distance, and then turned onto the page. The
    /// figure is the text the file carries for it, which is the one its author saw.
    /// </remarks>
    private void Dimension(
        XElement element, AffineTransform space, OdpRunningObjects fields, List<PlacedShape> shapes)
    {
        List<OdfStyleReference> cascade = StyleCascade(element);
        AffineTransform toPage =
            AffineTransform.Concat(Transform(element) ?? AffineTransform.Identity, space);
        DocPoint from = ShapeTransform.Apply(toPage, Point(element, "x1", "y1"));
        DocPoint to = ShapeTransform.Apply(toPage, Point(element, "x2", "y2"));

        double dx = Units(to.X) - Units(from.X), dy = Units(to.Y) - Units(from.Y);
        double length = Math.Sqrt((dx * dx) + (dy * dy)), angle = Math.Atan2(dy, dx);
        AffineTransform placement = AffineTransform.Concat(
            AffineTransform.Rotation(angle), AffineTransform.Translation(from.X.Emu, from.Y.Emu));

        double distance = Stated("line-distance", 800);
        double overhang = Stated("guide-overhang", 200);
        double gap = Stated("guide-distance", 100);
        double startGuide = Stated("start-guide", 0), endGuide = Stated("end-guide", 0);
        bool isBelow = Graphic(cascade, OdfNamespaces.Draw, "placing").Is("below");
        bool isAcross = Graphic(cascade, OdfNamespaces.Draw, "parallel").Is("true");

        Stroke? line = Line(cascade);
        double half = (line is null ? 0 : Units(line.Width)) / 2.0;

        // The text, laid out on its own: only its size and its insets matter below.
        SlideTextBody body = _isDrawing
            ? Coloured(DrawingBody(element, cascade, fields), _pageColour)
            : OdfTextBody.Read(_file, Paragraphs(element), [.. cascade, TextStyle(element)], fields);
        Margins insets = body.Insets;
        body = body with { Insets = Margins.Zero, Anchor = TextAnchor.Top };
        Length textWidth = body.Paragraphs.Count == 0 ? Length.Zero : Widest(body, Unlimited);
        Length textHeight = body.Paragraphs.Count == 0
            ? Length.Zero : SlideTextLayout.Height(body, textWidth, _fonts);
        List<PlacedGlyphRun> runs = body.Paragraphs.Count == 0 ? [] : SlideTextLayout.Place(
            body, new DocRect(DocPoint.Origin, new DocSize(textWidth, textHeight)), _fonts);

        // What stands clear of the line is the ink, not the line of text: a figure has nothing
        // below its baseline.
        (Length inkTop, Length inkBottom) = Ink(runs, textHeight);
        double wide = Units(textWidth), high = Units(inkBottom - inkTop);
        if (isAcross) (wide, high) = (high, wide);

        (double startWidth, double startHeight) = Head("start");
        (double endWidth, double endHeight) = Head("end");
        double heads = startHeight + endHeight, headsWide = startWidth + endWidth;
        double need = heads + (headsWide / 2), outside = (heads + headsWide) / 2;

        // Text is never read upside down; when the line runs the other way it is turned over and
        // changes sides with it.
        double degrees = angle * 180 / Math.PI;
        bool isTurnedOver = degrees > 45 || degrees < -135;

        string vertical = Graphic(cascade, OdfNamespaces.Draw, "measure-vertical-align").Value switch
        {
            "below" => "below",
            "center" => "center",
            _ => "above",
        };
        string horizontal = Graphic(cascade, OdfNamespaces.Draw, "measure-align").Value switch
        {
            "left" or "left-outside" => "left",
            "right" or "right-outside" => "right",
            "center" or "inside" => "center",
            _ => wide > length ? "left" : "center",
        };

        bool isSplit = vertical == "center" && horizontal == "center" && wide > 0;
        bool headsOutside = need > length || horizontal != "center"
            || (isSplit
                ? wide + need > length
                : wide > 0 && heads + (headsWide * 0.125) + wide > length);

        if (isBelow != (isTurnedOver && !isAcross))
            vertical = vertical switch { "above" => "below", "below" => "above", _ => vertical };

        double main = isBelow ? distance : -distance;

        if (headsOutside)
        {
            double left = outside, right = outside;
            if (horizontal == "left") left = startHeight + wide;
            if (horizontal == "right") right = endHeight + wide;
            Piece(-left, main, 0, main, start: false, end: true, tip: "start");
            Piece(length, main, length + right, main, start: true, end: false, tip: "end");
            if (!isSplit) Piece(0, main, length, main, start: false, end: false);
        }
        else if (isSplit)
        {
            double piece = (length - (wide + (heads * 0.25))) / 2;
            Piece(0, main, piece, main, start: true, end: false);
            Piece(length - piece, main, length, main, start: false, end: true);
        }
        else
        {
            Piece(0, main, length, main, start: true, end: true);
        }

        double far = isBelow ? distance + overhang : -(distance + overhang);
        Piece(0, isBelow ? gap - startGuide : startGuide - gap, 0, far, start: false, end: false);
        Piece(length, isBelow ? gap - endGuide : endGuide - gap, length, far, start: false, end: false);

        if (runs.Count == 0) return;

        double x = horizontal switch
        {
            "left" => -(startHeight + wide + (outside * 0.18) + half) - Units(insets.Right),
            "right" => length + endHeight + (outside * 0.18) + half + Units(insets.Left),
            _ => ((length - wide) / 2) + ((Units(insets.Left) - Units(insets.Right)) / 2.0),
        };
        double y = vertical switch
        {
            "above" => main - (high + (outside * 0.10) + half) - Units(insets.Bottom),
            "below" => main + (outside * 0.10) + half + Units(insets.Top),
            _ => main - (high / 2),
        };

        double turn = (isTurnedOver ? Math.PI : 0) - (isAcross ? Math.PI / 2 : 0);
        AffineTransform inside = AffineTransform.Concat(
            AffineTransform.Concat(
                AffineTransform.Translation(-textWidth.Emu / 2.0, -(inkTop + inkBottom).Emu / 2.0),
                AffineTransform.Rotation(turn)),
            AffineTransform.Translation(
                (x + (wide / 2)) * Length.EmuPerMm100, (y + (high / 2)) * Length.EmuPerMm100));

        shapes.Add(new PlacedShape
        {
            Name = Attribute(element, OdfNamespaces.Draw, "name"),
            Outline = new GraphicsPath(),
            Bounds = DocRect.Empty,
            Text = new PlacedText(runs, AffineTransform.Concat(inside, placement)),
        });

        double Stated(string name, double whenAbsent)
            => Graphic(cascade, OdfNamespaces.Draw, name).AsLength() is { } value ? Units(value) : whenAbsent;

        (double Width, double Height) Head(string end)
        {
            if (Marker(cascade, end) is not { } marker) return (0, 0);

            DocRect outline = marker.Outline.Bounds();
            double width = Units(marker.Width);
            double height = outline.Width <= Length.Zero
                ? 0 : width * outline.Height.Emu / outline.Width.Emu;
            return (width, marker.IsCentred ? height / 2 : height);
        }

        // One stretch, with the heads it has. `tip` names the head when it is not the one its end
        // would suggest: outside, the first piece *ends* in the start's head.
        void Piece(
            double x1, double y1, double x2, double y2, bool start, bool end, string? tip = null)
        {
            if (line is null) return;

            GraphicsPath path = ShapeTransform.Apply(
                placement,
                new GraphicsPath()
                    .MoveTo(new(Emu(x1), Emu(y1))).LineTo(new(Emu(x2), Emu(y2))));
            (GraphicsPath shaft, IReadOnlyList<GraphicsPath> markers) = LineEnds.ApplyMarkers(
                path,
                start ? Marker(cascade, tip ?? "start") : null,
                end ? Marker(cascade, tip ?? "end") : null);

            shapes.Add(new PlacedShape
            {
                Name = Attribute(element, OdfNamespaces.Draw, "name"),
                Outline = shaft,
                Bounds = shaft.Bounds(),
                Line = line,
            });
            foreach (GraphicsPath marker in markers)
            {
                shapes.Add(new PlacedShape
                {
                    Outline = marker, Bounds = DocRect.Empty, Fill = line.Paint, FillRule = FillRule.EvenOdd,
                });
            }
        }

        static Length Emu(double units) => Length.FromEmu((long)Math.Round(units * Length.EmuPerMm100));
    }

    /// <summary>The top and bottom of what is drawn, or of the line where no face says.</summary>
    private (Length Top, Length Bottom) Ink(List<PlacedGlyphRun> runs, Length height)
    {
        Length? top = null, bottom = null;

        foreach (PlacedGlyphRun placed in runs)
        {
            FontReference font = placed.Run.Font;
            (OpenTypeFace? face, _) = _fonts.Resolve(font.FamilyName, font.Weight, font.IsItalic);
            if (face is not { UnitsPerEm: > 0 }) return (Length.Zero, height);

            foreach (PositionedGlyph glyph in placed.Run.Glyphs)
            {
                if (GlyphInkExtents.Of(face, glyph.GlyphId) is not { } ink) return (Length.Zero, height);
                if (ink is (0, 0)) continue;

                Length above = placed.Run.Origin.Y
                    - (placed.Run.FontSize * ((double)ink.Above / face.UnitsPerEm));
                Length below = placed.Run.Origin.Y
                    + (placed.Run.FontSize * ((double)ink.Below / face.UnitsPerEm));
                if (top is null || above < top) top = above;
                if (bottom is null || below > bottom) bottom = below;
            }
        }

        return top is { } first && bottom is { } last ? (first, last) : (Length.Zero, height);
    }

    // -----------------------------------------------------------------------------------------
    // Scenes and tiles
    // -----------------------------------------------------------------------------------------

    /// <summary>A <c>dr3d:scene</c>, flattened to the front of what is in it.</summary>
    /// <remarks>
    /// Not a rendering: there is no camera, light or depth here. An extruded or turned object keeps
    /// the outline it was made from, fitted into the scene's box, a sphere is an ellipse and
    /// anything else the box, so that a preview shows that something of that colour is there.
    /// </remarks>
    private void SceneOf(XElement scene, AffineTransform space, List<PlacedShape> shapes)
    {
        DocSize size = new(
            Measure(scene, OdfNamespaces.SvgCompatible, "width"),
            Measure(scene, OdfNamespaces.SvgCompatible, "height"));
        if (size.IsEmpty) return;

        AffineTransform placement = AffineTransform.Concat(
            AffineTransform.Translation(
                Measure(scene, OdfNamespaces.SvgCompatible, "x").Emu,
                Measure(scene, OdfNamespaces.SvgCompatible, "y").Emu),
            space);

        List<(XElement Element, GraphicsPath? Outline)> solids = [.. scene.Descendants()
            .Where(child => child.Name.NamespaceName == OdfNamespaces.Dr3d
                && child.Name.LocalName is "extrude" or "rotate" or "sphere" or "cube")
            .Select(child => (child, OdfSvgPath.Parse(
                Attribute(child, OdfNamespaces.SvgCompatible, "d"), Mm100)))];

        DocRect? range = null;
        foreach ((_, GraphicsPath? outline) in solids)
        {
            if (outline?.Bounds() is { IsEmpty: false } own) range = range is { } so ? so.Union(own) : own;
        }

        foreach ((XElement solid, GraphicsPath? outline) in solids)
        {
            GraphicsPath front;
            if (outline is not null && range is { } all && solid.Name.LocalName == "extrude")
            {
                double sx = (double)size.Width.Emu / all.Width.Emu;
                double sy = (double)size.Height.Emu / all.Height.Emu;
                front = ShapeTransform.Apply(
                    new AffineTransform(sx, 0, 0, sy, -all.Left.Emu * sx, -all.Top.Emu * sy), outline);
            }
            else
            {
                front = SlidePresetGeometry.Of(
                    solid.Name.LocalName == "sphere" ? "ellipse" : "rect", size).Outline;
            }

            AddOutline(solid, ShapeTransform.Apply(placement, front), isClosed: true, text: null, shapes);
        }
    }

    /// <summary>The one tile of a picture fill that does not repeat.</summary>
    private PlacedShape? SingleBitmap(IReadOnlyList<OdfStyleReference> cascade, DocRect box)
    {
        if (!Graphic(cascade, OdfNamespaces.Draw, "fill").Is("bitmap")
            || !Graphic(cascade, OdfNamespaces.Style, "repeat").Is("no-repeat")
            || Tile(cascade, box) is not { } tile)
        {
            return null;
        }

        DocRect whole = new(tile.TileOffset, tile.TileSize);
        Length left = Longest(whole.Left, box.Left), top = Longest(whole.Top, box.Top);
        Length right = whole.Right < box.Right ? whole.Right : box.Right;
        Length bottom = whole.Bottom < box.Bottom ? whole.Bottom : box.Bottom;
        if (right <= left || bottom <= top) return null;

        DocRect seen = new(left, top, right - left, bottom - top);
        return new PlacedShape { Outline = GraphicsPath.Rectangle(seen), Bounds = seen, Fill = tile };
    }
}
