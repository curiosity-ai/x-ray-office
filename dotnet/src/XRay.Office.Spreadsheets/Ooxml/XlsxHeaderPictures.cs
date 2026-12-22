using System.Globalization;
using System.Xml.Linq;
using XRay.Office.Containers;
using XRay.Office.Containers.Ooxml;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.Ooxml;
using XRay.Office.Spreadsheets.Layout;
using XRay.Office.Vector;

namespace XRay.Office.Spreadsheets.Ooxml;

/// <summary>
/// The pictures of a sheet's header and footer, from the drawing <c>legacyDrawingHF</c> names.
/// </summary>
/// <remarks>
/// ECMA-376 part 1, 18.3.1.36. A header states a picture as <c>&amp;G</c> and nothing more; the part
/// holds one VML shape per section, and the shape's <c>id</c> says which: <c>L</c>, <c>C</c> or
/// <c>R</c>, then <c>H</c> or <c>F</c>, then <c>FIRST</c> or <c>EVEN</c> for the other two pairs of
/// strings. The size is the shape's own; its margins are not used.
/// </remarks>
internal static class XlsxHeaderPictures
{
    /// <summary>The largest side a stated size may have; past it the picture is left out.</summary>
    private const double MaximumPoints = 7200;

    /// <summary>The setup with each section's picture in it.</summary>
    public static SheetPrintSetup Apply(
        SheetPrintSetup setup, IPackage package, string? sheetPartName, XElement? worksheet)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(package);

        SheetHeaderFooter?[] bands = [setup.Header, setup.Footer, setup.FirstHeader, setup.FirstFooter];
        if (!bands.Any(States)) return setup;

        if (sheetPartName is null || package is not OpcPackage opc) return setup;
        string? id = worksheet
            ?.Element(XName.Get("legacyDrawingHF", OoxmlNamespaces.SpreadsheetML))
            ?.Attribute(XName.Get("id", XlsxLegacyPictures.RelationshipNamespace))?.Value;
        if (id is null) return setup;

        OpcXml.Relationship drawing =
            opc.GetRelationships(sheetPartName).FirstOrDefault(candidate => candidate.Id == id);
        if (drawing.Target is null || drawing.IsExternal || opc.GetPart(drawing.Target) is not { } vml)
            return setup;

        XElement? root;
        using (Stream content = vml.Open()) root = OoxmlXml.TryLoad(content, out _);
        if (root is null) return setup;

        Dictionary<string, OpcXml.Relationship> images = [];
        foreach (OpcXml.Relationship image in opc.GetRelationships(vml.Name)) images[image.Id] = image;

        Dictionary<string, SheetHeaderPicture> pictures = new(StringComparer.OrdinalIgnoreCase);
        foreach (XElement shape in root.Descendants(XName.Get("shape", XlsxVml.Namespace)))
        {
            if (shape.Attribute("id")?.Value is not { } section || pictures.ContainsKey(section)) continue;
            if (Picture(shape, opc, images) is { } picture) pictures[section] = picture;
        }

        return setup with
        {
            Header = Fill(setup.Header, "H"),
            Footer = Fill(setup.Footer, "F"),
            FirstHeader = Fill(setup.FirstHeader, "HFIRST"),
            FirstFooter = Fill(setup.FirstFooter, "FFIRST"),
        };

        static bool States(SheetHeaderFooter? band)
            => band is not null
                && (band.Left.PictureLine ?? band.Centre.PictureLine ?? band.Right.PictureLine) is not null;

        SheetHeaderFooter? Fill(SheetHeaderFooter? band, string suffix)
            => band is null
                ? null
                : new SheetHeaderFooter(
                    band.Left with { Picture = pictures.GetValueOrDefault("L" + suffix) },
                    band.Centre with { Picture = pictures.GetValueOrDefault("C" + suffix) },
                    band.Right with { Picture = pictures.GetValueOrDefault("R" + suffix) });
    }

    private static SheetHeaderPicture? Picture(
        XElement shape, OpcPackage package, Dictionary<string, OpcXml.Relationship> images)
    {
        XElement? data = shape.Element(XName.Get("imagedata", XlsxVml.Namespace));
        string? relationship =
            data?.Attribute(XName.Get("relid", XlsxVml.OfficeNamespace))?.Value
            ?? data?.Attribute(XName.Get("id", XlsxLegacyPictures.RelationshipNamespace))?.Value;

        string? style = shape.Attribute("style")?.Value;
        if (relationship is null || Size(style, "width") is not { } width
            || Size(style, "height") is not { } height)
        {
            return null;
        }

        (RasterImage? raster, Lazy<VectorImage>? vector) =
            XlsxDrawings.LoadImage(package, images, relationship);

        return raster is null && vector is null
            ? null
            : new SheetHeaderPicture(vector is null ? raster : null, vector, width, height);
    }

    /// <summary>A length property of a VML style, or null when it is absent, empty or absurd.</summary>
    private static Length? Size(string? style, string name)
    {
        foreach (string declaration in (style ?? string.Empty).Split(';'))
        {
            int colon = declaration.IndexOf(':');
            if (colon < 0 || !declaration.AsSpan(0, colon).Trim().Equals(name, StringComparison.OrdinalIgnoreCase))
                continue;

            ReadOnlySpan<char> value = declaration.AsSpan(colon + 1).Trim();
            int digits = 0;
            while (digits < value.Length && (char.IsAsciiDigit(value[digits]) || value[digits] is '.' or '-')) digits++;

            if (!double.TryParse(value[..digits], NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                return null;

            double points = value[digits..].Trim() switch
            {
                "in" => number * 72,
                "cm" => number * 72 / 2.54,
                "mm" => number * 72 / 25.4,
                "pc" => number * 12,
                "pt" => number,
                _ => number * 0.75,     // px, and the unitless form, which is a pixel too
            };

            return points is > 0 and <= MaximumPoints ? Length.FromPoints(points) : null;
        }

        return null;
    }
}
