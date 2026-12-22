using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.MsBinary.Escher;
using XRay.Office.Ooxml.DrawingML;
using XRay.Office.Text.Fonts;
using XRay.Office.WordProcessing.Layout;

namespace XRay.Office.WordProcessing.Ww8;

/// <summary>
/// A WordArt shape of a <c>.doc</c>, whose words are a property of the shape and are drawn as its outline.
/// </summary>
/// <remarks>
/// <c>SvxMSDffManager::ImportShape</c>, <c>msdffimp.cxx</c>:4425-4530. The words are nowhere in the
/// document's text, so a reader that takes the shape for a text box draws an empty white one: the title
/// across a newsletter's masthead was lost that way (words-10).
/// </remarks>
internal static class Ww8Fontwork
{
    private const ushort Words = 192;
    private const ushort Size = 195;
    private const ushort Family = 197;
    private const ushort IsWordArt = 241;
    private const ushort KeepsSize = 249;
    private const ushort Bold = 250;
    private const ushort Italic = 251;
    private const ushort FirstAdjustment = 327;
    private const int MostAdjustments = 8;

    /// <summary>The name Word gives a watermark, the only one whose height is measured afresh.</summary>
    private const string Watermark = "PowerPlusWaterMarkObject";

    /// <summary>The frame with its words for an outline, or as it was when the shape is no WordArt.</summary>
    /// <param name="frame">The frame built for the shape.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="fonts">Where to look for the family the shape names.</param>
    public static PageFrame Apply(PageFrame frame, EscherShape? shape, LayoutFonts fonts)
    {
        if (shape is null || !shape.Properties.Boolean(IsWordArt)) return frame;
        if (Fontwork.FontworkTypeOfShapeType(shape.ShapeType) is not { } type) return frame;
        if (shape.Properties.Text(Words) is not { } words) return frame;

        OpenTypeFace? face = fonts.Face(
            shape.Properties.Text(Family),
            shape.Properties.Boolean(Bold) ? 700 : 400,
            shape.Properties.Boolean(Italic));
        if (face is null) return frame;

        DocSize box = Box(frame.Size, shape, words, face);

        GraphicsPath? outline = Fontwork.Outline(new FontworkRequest
        {
            FontworkType = type,
            AdjustmentValues = Adjustments(shape.Properties),
            KeepsFontSize = shape.Properties.Boolean(KeepsSize),
            Box = box,
            Lines = words.ReplaceLineEndings("\n").Split('\n'),
            Face = face,

            // Only a shape that keeps its size reads it, and the size is a 16.16 number of points.
            FontSize = Length.FromPoints(Math.Clamp(shape.Properties.Value(Size, 36 << 16) / 65536.0, 1, 4000)),
        });

        // The letters are the shape: its fill and line are theirs, and it has no box of its own.
        return outline is null
            ? frame
            : frame with
            {
                Size = box,
                FillOutline = outline,
                StrokeOutline = outline,
                Preset = null,
                Adjustments = null,
                MirrorsOutlineAcross = false,
                MirrorsOutlineDown = false,
                IsImage = false,
            };
    }

    /// <summary>A watermark is drawn no taller than its words are at the width stated.</summary>
    private static DocSize Box(DocSize stated, EscherShape shape, string words, OpenTypeFace face)
    {
        if (shape.Name?.StartsWith(Watermark, StringComparison.Ordinal) != true) return stated;

        double advance = 0;
        foreach (char character in words) advance += face.AdvanceForCharacter(character);

        double height = face.Horizontal.Ascender - face.Horizontal.Descender;
        if (advance <= 0 || height <= 0) return stated;

        Length measured = Length.FromEmu((long)Math.Round(stated.Width.Emu * height / advance));
        return measured < stated.Height ? new DocSize(stated.Width, measured) : stated;
    }

    /// <summary>
    /// The adjustments the shape states, in the units its preset is written in, or null for none.
    /// </summary>
    private static List<double>? Adjustments(EscherPropertyTable properties)
    {
        List<double> values = [];
        for (int i = 0; i < MostAdjustments; i++)
        {
            ushort id = (ushort)(FirstAdjustment + i);
            if (!properties.Has(id)) break;
            values.Add(properties.SignedValue(id));
        }

        return values.Count > 0 ? values : null;
    }
}
