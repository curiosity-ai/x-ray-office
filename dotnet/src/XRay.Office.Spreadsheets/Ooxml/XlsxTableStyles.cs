using System.Xml.Linq;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.Spreadsheets.Layout;

namespace XRay.Office.Spreadsheets.Ooxml;

/// <summary>
/// The styles a workbook's tables are drawn in: its own <c>tableStyles</c> and the presets.
/// </summary>
/// <remarks>
/// A <c>tableStyle</c> names one <c>dxf</c> per part of the table, and a <c>table</c> part names the
/// style and says which parts are shown. A style of the workbook's own is looked for first, by
/// exact name, so a workbook redefining a preset gets its own version. A name that is neither
/// draws nothing.
/// </remarks>
internal sealed class XlsxTableStyles
{
    private readonly Dictionary<string, Dictionary<SheetTablePart, SheetTableElement>?> _styles =
        new(StringComparer.Ordinal);

    private readonly Dictionary<string, XElement> _stated = new(StringComparer.Ordinal);
    private readonly List<XElement> _differences;
    private readonly XlsxPalette _palette;
    private readonly bool _hasTheme;

    /// <param name="styleSheet">The <c>styleSheet</c> root, or null when the workbook has none.</param>
    /// <param name="theme">The <c>theme</c> root the presets take every colour from.</param>
    public XlsxTableStyles(XElement? styleSheet, XElement? theme)
    {
        _palette = XlsxPalette.Read(styleSheet, theme);
        _hasTheme = theme is not null;
        _differences = [.. Xlsx.Children(Xlsx.Child(styleSheet, "dxfs"), "dxf")];

        foreach (XElement style in Xlsx.Children(Xlsx.Child(styleSheet, "tableStyles"), "tableStyle"))
        {
            if (Xlsx.Attribute(style, "name") is { Length: > 0 } name) _stated.TryAdd(name, style);
        }
    }

    /// <summary>The styled tables of one sheet.</summary>
    /// <param name="tables">The sheet's <c>table</c> roots.</param>
    /// <param name="worksheet">The sheet, for the rows a filter hides.</param>
    public List<SheetTableStyle> For(IReadOnlyList<XElement> tables, XElement? worksheet)
    {
        ArgumentNullException.ThrowIfNull(tables);

        List<SheetTableStyle> styled = [];
        List<int>? hidden = null;

        foreach (XElement table in tables)
        {
            XElement? info = Xlsx.Child(table, "tableStyleInfo");
            if (Xlsx.Attribute(info, "name") is not { Length: > 0 } name) continue;
            if (Elements(name) is not { Count: > 0 } elements) continue;
            if (RangeOf(Xlsx.Attribute(table, "ref")) is not { } range) continue;

            // Only a filter's rows are skipped by the bands. A row somebody hid by hand keeps its
            // place in them: `ScDocument::CountNonFilteredRows`.
            bool filters = Xlsx.Children(Xlsx.Child(table, "autoFilter"), "filterColumn").Any();
            if (filters) hidden ??= HiddenRows(worksheet);

            SheetTableStyle style = new()
            {
                Range = range,
                HasHeader = (Xlsx.Integer(table, "headerRowCount") ?? 1) > 0,
                HasTotals = (Xlsx.Integer(table, "totalsRowCount") ?? 0) > 0,
                ShowsFirstColumn = Xlsx.Flag(info!, "showFirstColumn"),
                ShowsLastColumn = Xlsx.Flag(info!, "showLastColumn"),
                ShowsRowStripes = Xlsx.Flag(info!, "showRowStripes"),
                ShowsColumnStripes = Xlsx.Flag(info!, "showColumnStripes"),
                FilteredRows = filters ? hidden! : [],
            };

            foreach ((SheetTablePart part, SheetTableElement element) in elements)
                style.Set(part, element);
            styled.Add(style);
        }

        return styled;
    }

    private Dictionary<SheetTablePart, SheetTableElement>? Elements(string name)
    {
        if (_styles.TryGetValue(name, out Dictionary<SheetTablePart, SheetTableElement>? found))
            return found;

        Dictionary<SheetTablePart, SheetTableElement>? elements =
            _stated.TryGetValue(name, out XElement? stated) ? ReadStated(stated)
            : XlsxBuiltInTableStyles.Find(name) is { } preset ? ReadPreset(preset)
            : null;

        _styles[name] = elements;
        return elements;
    }

    // ------------------------------------------------------------------------- the workbook's own

    private Dictionary<SheetTablePart, SheetTableElement> ReadStated(XElement style)
    {
        Dictionary<SheetTablePart, SheetTableElement> elements = [];

        foreach (XElement stated in Xlsx.Children(style, "tableStyleElement"))
        {
            SheetTablePart? part = Xlsx.Attribute(stated, "type") switch
            {
                "wholeTable" => SheetTablePart.WholeTable,
                "headerRow" => SheetTablePart.HeaderRow,
                "totalRow" => SheetTablePart.TotalRow,
                "firstColumn" => SheetTablePart.FirstColumn,
                "lastColumn" => SheetTablePart.LastColumn,
                "firstRowStripe" => SheetTablePart.FirstRowStripe,
                "secondRowStripe" => SheetTablePart.SecondRowStripe,
                "firstColumnStripe" => SheetTablePart.FirstColumnStripe,
                "secondColumnStripe" => SheetTablePart.SecondColumnStripe,
                "firstHeaderCell" => SheetTablePart.FirstHeaderCell,
                "lastHeaderCell" => SheetTablePart.LastHeaderCell,
                "firstTotalCell" => SheetTablePart.FirstTotalCell,
                "lastTotalCell" => SheetTablePart.LastTotalCell,

                // The rest are a pivot table's.
                _ => null,
            };
            if (part is not { } known) continue;

            XElement? difference =
                Xlsx.Integer(stated, "dxfId") is { } id && id >= 0 && id < _differences.Count
                    ? _differences[id]
                    : null;

            // A stripe that states no format still states its width.
            elements[known] = ReadElement(difference, Xlsx.Integer(stated, "size") ?? 1);
        }

        return elements;
    }

    private SheetTableElement ReadElement(XElement? difference, int size)
    {
        XElement? border = Xlsx.Child(difference, "border");

        return new SheetTableElement(
            XlsxConditionalStyles.ReadText(difference, _palette),
            XlsxPatternFill.Resolve(Xlsx.Child(difference, "fill"), _palette, differential: true),
            Edge("left") ?? Edge("start"),
            Edge("right") ?? Edge("end"),
            Edge("top"),
            Edge("bottom"),
            Edge("vertical"),
            Edge("horizontal"),
            size);

        SheetBorder? Edge(string name)
            => XlsxCellDecoration.Edge(Xlsx.Child(border, name), _palette) is { IsNone: false } line
                ? line
                : null;
    }

    // -------------------------------------------------------------------------------- the presets

    private Dictionary<SheetTablePart, SheetTableElement> ReadPreset(string line)
    {
        Dictionary<SheetTablePart, SheetTableElement> elements = [];

        foreach (string stated in line.Split(" | "))
        {
            string[] tokens = stated.Split(' ');
            SheetTablePart part = tokens[0] switch
            {
                "H" => SheetTablePart.HeaderRow,
                "T" => SheetTablePart.TotalRow,
                "F" => SheetTablePart.FirstColumn,
                "L" => SheetTablePart.LastColumn,
                "R" => SheetTablePart.FirstRowStripe,
                "r" => SheetTablePart.SecondRowStripe,
                "C" => SheetTablePart.FirstColumnStripe,
                "c" => SheetTablePart.SecondColumnStripe,
                _ => SheetTablePart.WholeTable,
            };

            SheetTableElement element = new(default, null);
            foreach (string token in tokens.AsSpan(1))
            {
                element = token[0] switch
                {
                    'f' => element with { Background = ColourOf(token.AsSpan(1)) },
                    't' => element with { Text = new() { Colour = ColourOf(token.AsSpan(1)) } },
                    'B' => element with
                    {
                        Text = new() { Colour = ColourOf(token.AsSpan(1)), FontWeight = 700 },
                    },
                    'u' => element with { Top = LineOf(token) },
                    'd' => element with { Bottom = LineOf(token) },
                    'l' => element with { Left = LineOf(token) },
                    'r' => element with { Right = LineOf(token) },
                    'h' => element with { Horizontal = LineOf(token) },
                    'v' => element with { Vertical = LineOf(token) },
                    _ => element,
                };
            }

            elements[part] = element;
        }

        return elements;
    }

    private SheetBorder LineOf(string token)
    {
        Colour colour = ColourOf(token.AsSpan(2));
        return token[1] switch
        {
            ':' => new SheetBorder(
                Length.FromTwips(10), Length.FromTwips(15), Length.FromTwips(10), colour),
            '=' => SheetBorder.Line(Length.FromTwips(35), colour),
            '#' => SheetBorder.Line(Length.FromTwips(50), colour),
            _ => SheetBorder.Line(Length.FromTwips(15), colour),
        };
    }

    private Colour ColourOf(ReadOnlySpan<char> token)
    {
        int slot = token[0] - '0';
        Colour colour = (_hasTheme ? _palette.Theme(slot) : null) ?? Colour.FromRgb(OfficeTheme[slot]);
        return token.Length > 1
            ? XlsxTint.Apply(colour, XlsxBuiltInTableStyles.Tints[token[1] - 'a'])
            : colour;
    }

    /// <summary>The colours a workbook without a theme part has: Office's own, by index.</summary>
    private static ReadOnlySpan<uint> OfficeTheme =>
        [0xFFFFFF, 0x000000, 0xEEECE1, 0x1F497D, 0x4F81BD, 0xC0504D, 0x9BBB59, 0x8064A2, 0x4BACC6, 0xF79646];

    // ------------------------------------------------------------------------------ the worksheet

    private static List<int> HiddenRows(XElement? worksheet)
    {
        List<int> hidden = [];
        int expected = 0;
        foreach (XElement row in Xlsx.Children(Xlsx.Child(worksheet, "sheetData"), "row"))
        {
            int index = (Xlsx.Integer(row, "r") - 1) ?? expected;
            if (index < 0) index = expected;
            expected = index + 1;
            if (Xlsx.Flag(row, "hidden")) hidden.Add(index);
        }

        hidden.Sort();
        return hidden;
    }

    private static SheetRange? RangeOf(string? reference)
        => Xlsx.TryParseRange(
               reference, out int firstColumn, out int firstRow, out int lastColumn, out int lastRow)
           && firstColumn <= lastColumn && firstRow <= lastRow
            ? new SheetRange(firstColumn, firstRow, lastColumn, lastRow)
            : null;
}
