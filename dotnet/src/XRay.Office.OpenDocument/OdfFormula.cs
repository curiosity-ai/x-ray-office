using System.Globalization;
using System.Xml.Linq;

using XRay.Office.Containers;
using XRay.Office.Vector.Formulas;

namespace XRay.Office.OpenDocument;

/// <summary>
/// A formula a frame embeds: a <c>draw:object</c> whose document is MathML.
/// </summary>
/// <remarks>
/// LibreOffice draws the picture stored beside the object and lays the formula out only when there is none, so
/// that is the order here too.
/// </remarks>
public static class OdfFormula
{
    /// <summary>
    /// Finds the <c>math</c> element a <c>draw:frame</c> embeds, or null when it embeds something else.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="file">The document, for reaching a packaged sub-document's part.</param>
    public static XElement? Locate(XElement frame, OdfFile? file)
    {
        ArgumentNullException.ThrowIfNull(frame);

        if (frame.Element(XName.Get("object", OdfNamespaces.Draw)) is not { } embedded) return null;
        if (embedded.Elements().FirstOrDefault(IsMath) is { } inline) return inline;
        if (file is null || Folder(embedded) is not { } folder) return null;

        using Stream? content = file.OpenPart(folder + "/content.xml");
        return content is not null && OdfXml.TryLoad(content, out _)?.Root is { } root && IsMath(root) ? root : null;
    }

    /// <summary>The characters of a formula, in order and on one line.</summary>
    /// <param name="math">The <c>math</c> element, or null for none.</param>
    public static string TextOf(XElement? math)
        => math is null
            ? string.Empty
            : string.Concat(math.Descendants()
                .Where(static token => token.Name.LocalName is "mi" or "mn" or "mo" or "mtext" or "ms")
                .Select(static token => token.Value));

    /// <summary>
    /// Lays out the formula a <c>draw:frame</c> embeds, in the format its settings state.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="file">The document.</param>
    /// <returns>Null when the frame embeds no formula, or one that cannot be laid out.</returns>
    public static FormulaPicture? Draw(XElement frame, OdfFile? file)
        => Locate(frame, file) is { } math && MathMlFormula.Read(math) is { } text
            ? FormulaRenderer.Draw(text, Format(frame, file))
            : null;

    private static bool IsMath(XElement element) => element.Name.LocalName == "math";

    private static string? Folder(XElement embedded)
    {
        string? target = embedded.Attribute(XName.Get("href", OdfNamespaces.XLink))?.Value.Trim();
        if (string.IsNullOrEmpty(target) || target.Contains("://", StringComparison.Ordinal)) return null;

        target = (target.StartsWith("./", StringComparison.Ordinal) ? target[2..] : target).TrimEnd('/');
        return target.Length == 0 ? null : target;
    }

    private static FormulaFormat Format(XElement frame, OdfFile? file)
    {
        if (file is null
            || frame.Element(XName.Get("object", OdfNamespaces.Draw)) is not { } embedded
            || Folder(embedded) is not { } folder)
        {
            return FormulaFormat.Default;
        }

        using Stream? settings = file.OpenPart(folder + "/settings.xml");
        if (settings is null || OdfXml.TryLoad(settings, out _)?.Root is not { } root) return FormulaFormat.Default;

        Dictionary<string, string> items = new(StringComparer.Ordinal);
        foreach (XElement item in root.Descendants())
        {
            if (item.Name.LocalName == "config-item"
                && item.Attributes().FirstOrDefault(static a => a.Name.LocalName == "name")?.Value is { } name)
            {
                items.TryAdd(name, item.Value.Trim());
            }
        }

        int? Number(string name)
            => items.TryGetValue(name, out string? text)
               && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                ? value
                : null;
        bool Flag(string name) => items.GetValueOrDefault(name) == "true";

        Dictionary<FormulaDistance, int> distances = [];
        foreach ((string name, FormulaDistance distance) in Distances)
        {
            if (Number(name) is { } value) distances[distance] = value;
        }

        int height = Math.Clamp(Number("BaseFontHeight") ?? 12, 2, FormulaFormat.MaximumBaseHeight / 20) * 20;
        Dictionary<FormulaRelativeSize, int> sizes = [];
        foreach ((string name, FormulaRelativeSize size) in Sizes)
        {
            if (Number(name) is { } value) sizes[size] = value;
        }

        Dictionary<FormulaFontRole, FormulaFontChoice> fonts = [];
        foreach ((string family, string style, FormulaFontRole role) in Fonts)
        {
            if (items.GetValueOrDefault(family) is { Length: > 0 } named)
            {
                fonts[role] = new FormulaFontChoice(
                    named,
                    Flag($"Font{style}IsBold"),
                    items.TryGetValue($"Font{style}IsItalic", out string? italic)
                        ? italic == "true"
                        : role == FormulaFontRole.Variable);
            }
        }

        return new FormulaFormat
        {
            BaseHeight = height,
            IsTextMode = Flag("IsTextMode"),
            ScalesNormalBrackets = Flag("IsScaleAllBrackets"),
            GreekStyle = Number("GreekCharStyle") ?? 0,
            Alignment = Math.Clamp(Number("Alignment") ?? 1, 0, 2) - 1,
        }.With(distances, sizes, fonts);
    }

    private static readonly (string Name, FormulaDistance Distance)[] Distances =
    [
        ("RelativeSpacing", FormulaDistance.Horizontal), ("RelativeLineSpacing", FormulaDistance.Vertical),
        ("RelativeRootSpacing", FormulaDistance.Root), ("RelativeIndexSuperscript", FormulaDistance.Superscript),
        ("RelativeIndexSubscript", FormulaDistance.Subscript),
        ("RelativeFractionNumeratorHeight", FormulaDistance.Numerator),
        ("RelativeFractionDenominatorDepth", FormulaDistance.Denominator),
        ("RelativeFractionBarExcessLength", FormulaDistance.Fraction),
        ("RelativeFractionBarLineWeight", FormulaDistance.StrokeWidth),
        ("RelativeUpperLimitDistance", FormulaDistance.UpperLimit),
        ("RelativeLowerLimitDistance", FormulaDistance.LowerLimit),
        ("RelativeBracketExcessSize", FormulaDistance.BracketSize),
        ("RelativeBracketDistance", FormulaDistance.BracketSpace),
        ("RelativeMatrixLineSpacing", FormulaDistance.MatrixRow),
        ("RelativeMatrixColumnSpacing", FormulaDistance.MatrixColumn),
        ("RelativeSymbolPrimaryHeight", FormulaDistance.OrnamentSize),
        ("RelativeSymbolMinimumHeight", FormulaDistance.OrnamentSpace),
        ("RelativeOperatorExcessSize", FormulaDistance.OperatorSize),
        ("RelativeOperatorSpacing", FormulaDistance.OperatorSpace),
        ("RelativeScaleBracketExcessSize", FormulaDistance.NormalBracketSize),
        ("LeftMargin", FormulaDistance.LeftSpace), ("RightMargin", FormulaDistance.RightSpace),
        ("TopMargin", FormulaDistance.TopSpace), ("BottomMargin", FormulaDistance.BottomSpace),
    ];

    private static readonly (string Name, FormulaRelativeSize Size)[] Sizes =
    [
        ("RelativeFontHeightText", FormulaRelativeSize.Text), ("RelativeFontHeightIndices", FormulaRelativeSize.Index),
        ("RelativeFontHeightFunctions", FormulaRelativeSize.Function),
        ("RelativeFontHeightOperators", FormulaRelativeSize.Operator),
        ("RelativeFontHeightLimits", FormulaRelativeSize.Limits),
    ];

    private static readonly (string Family, string Style, FormulaFontRole Role)[] Fonts =
    [
        ("FontNameVariables", "Variables", FormulaFontRole.Variable),
        ("FontNameFunctions", "Functions", FormulaFontRole.Function),
        ("FontNameNumbers", "Numbers", FormulaFontRole.Number), ("FontNameText", "Text", FormulaFontRole.Text),
        ("CustomFontNameSerif", "Serif", FormulaFontRole.Serif), ("CustomFontNameSans", "Sans", FormulaFontRole.Sans),
        ("CustomFontNameFixed", "Fixed", FormulaFontRole.Fixed),
    ];
}
