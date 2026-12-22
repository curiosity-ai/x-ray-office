using System.Xml.Linq;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Threading;
using XRay.Office.Core.Units;
using XRay.Office.Spreadsheets.Layout;

namespace XRay.Office.Spreadsheets.Ooxml;

/// <summary>
/// Reads a worksheet's sparklines, the small charts Excel 2010 draws in cells.
/// </summary>
/// <remarks>
/// <para>
/// They are an extension of the worksheet part ([MS-XLSX] 2.6.32, <c>x14:sparklineGroups</c>): each group
/// states how its sparklines look, and each sparkline a range of values and the cell it is drawn in. The
/// range may be a defined name, which LibreOffice does not resolve. The values are the cells' stored results.
/// </para>
/// <para>
/// A scale is each sparkline's own, the whole group's, or stated (<c>minAxisType</c>,
/// <c>maxAxisType</c>). LibreOffice reads the second and draws it as the first. A <c>dateAxis</c> is not
/// followed, by either: the values are drawn at equal distances.
/// </para>
/// </remarks>
internal static class XlsxSparklines
{
    /// <summary>Reads a worksheet's values and its hidden rows and columns.</summary>
    public static SheetSparklineSource ReadSource(XElement worksheet, XlsxSharedStrings shared)
    {
        HashSet<int> rows = [];
        int expected = 0;
        foreach (XElement row in Xlsx.Children(Xlsx.Child(worksheet, "sheetData"), "row"))
        {
            int index = (Xlsx.Integer(row, "r") - 1) ?? expected;
            expected = index + 1;
            if (Xlsx.Flag(row, "hidden")) rows.Add(index);
        }

        List<(int First, int Last)> columns = [];
        foreach (XElement run in Xlsx.Children(Xlsx.Child(worksheet, "cols"), "col"))
        {
            if (Xlsx.Flag(run, "hidden"))
                columns.Add(((Xlsx.Integer(run, "min") ?? 0) - 1, (Xlsx.Integer(run, "max") ?? 0) - 1));
        }

        // Kept once found: a range asks about the same column for each of its cells.
        Dictionary<int, bool> known = [];
        return new SheetSparklineSource(
            XlsxConditionalStyles.ReadSheet(worksheet, shared),
            (row, column) => rows.Contains(row) || IsHidden(column));

        bool IsHidden(int column)
        {
            if (!known.TryGetValue(column, out bool hidden))
            {
                hidden = columns.Exists(run => column >= run.First && column <= run.Last);
                known[column] = hidden;
            }

            return hidden;
        }
    }

    /// <summary>Reads the sparklines, keyed by the cell each is drawn in.</summary>
    /// <param name="worksheet">The worksheet part's root.</param>
    /// <param name="sheetName">The sheet's own name, for a range that names none.</param>
    /// <param name="palette">The workbook's colours.</param>
    /// <param name="source">Finds a worksheet by its name.</param>
    /// <param name="workbook">The workbook part's root, whose defined names a range may be.</param>
    public static IReadOnlyDictionary<(int Row, int Column), SheetSparkline> Read(
        XElement? worksheet, string sheetName, XlsxPalette palette, Func<string, SheetSparklineSource?> source,
        XElement? workbook = null)
    {
        SheetSparklineReader reader = new();
        XElement? extensions = Xlsx.Child(worksheet, "extLst");
        if (extensions is null) return reader.Sparklines;

        Dictionary<string, Dictionary<string, string>> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (XElement group in extensions.Descendants().Where(one => one.Name.LocalName == "sparklineGroup"))
        {
            OfficeOperation.Poll();
            reader.Add(
                new SheetSparklineGroup
                {
                    Style = StyleOf(group, palette),
                    EmptyCells = Xlsx.Attribute(group, "displayEmptyCellsAs") switch
                    {
                        "gap" => SheetSparklineEmptyCells.Gap,
                        "span" => SheetSparklineEmptyCells.Span,
                        _ => SheetSparklineEmptyCells.Zero,
                    },
                    ShowsHidden = Xlsx.Flag(group, "displayHidden"),
                    RightToLeft = Xlsx.Flag(group, "rightToLeft"),
                    Minimum = ScaleOf(group, "min"),
                    Maximum = ScaleOf(group, "max"),
                },
                CellsOf(group));
        }

        return reader.Sparklines;

        IEnumerable<SheetSparklineCells> CellsOf(XElement group)
        {
            foreach (XElement one in group.Descendants().Where(one => one.Name.LocalName == "sparkline"))
            {
                OfficeOperation.Poll();
                string? range = one.Elements().FirstOrDefault(part => part.Name.LocalName == "f")?.Value;
                string? target = one.Elements().FirstOrDefault(part => part.Name.LocalName == "sqref")?.Value;
                if (range is null
                    || !SheetAddress.TryParseRange(target?.Trim(), out SheetRange cell)
                    || cell.RowCount != 1 || cell.ColumnCount != 1
                    || AreaOf(range) is not { } area
                    || source(area.Sheet) is not { } sheet)
                {
                    continue;
                }

                yield return new SheetSparklineCells(cell.FirstRow, cell.FirstColumn, sheet, area.Range);
            }
        }

        (string Sheet, SheetRange Range)? AreaOf(string formula)
        {
            (string sheet, string reference) = Split(FirstOf(formula), sheetName);

            // A name of the workbook is written with its file in place of a sheet, `[0]!Name`, and a
            // sheet's own with the sheet. Looked for first: a short name reads as a column too.
            string scope = sheet.StartsWith('[') ? sheetName : sheet;
            if (!string.Equals(scope, sheetName, StringComparison.OrdinalIgnoreCase) && source(scope) is null)
                return null;
            if (!names.TryGetValue(scope, out Dictionary<string, string>? known))
                names[scope] = known = XlsxConditionalStyles.DefinedNames(workbook, scope);
            if (known.TryGetValue(reference, out string? body)) (sheet, reference) = Split(FirstOf(body), scope);

            return SheetAddress.TryParseRange(reference, out SheetRange range) ? (sheet, range) : null;
        }
    }

    /// <summary>The first of a formula's areas, which is the only one a sparkline is drawn from.</summary>
    /// <remarks><c>rRangeList[0]</c>, <c>sc/source/ui/inc/SparklineRenderer.hxx</c>.</remarks>
    private static string FirstOf(string formula)
        => SheetAddress.SplitList(formula, ' ').FirstOrDefault() is { } first
            ? SheetAddress.SplitList(first, ',').FirstOrDefault() ?? string.Empty
            : string.Empty;

    private static (string Sheet, string Reference) Split(string text, string sheetName)
    {
        int mark = text.LastIndexOf('!');
        if (mark < 0) return (sheetName, text);

        string name = text[..mark].Trim();
        if (name.Length > 1 && name[0] == '\'' && name[^1] == '\'')
            name = name[1..^1].Replace("''", "'", StringComparison.Ordinal);
        return (name, text[(mark + 1)..].Trim());
    }

    private static SheetSparklineScale ScaleOf(XElement group, string end)
        => Xlsx.Attribute(group, end + "AxisType") switch
        {
            "group" => new SheetSparklineScale(null, true),
            "custom" => new SheetSparklineScale(
                Xlsx.Double(Xlsx.Attribute(group, end is "min" ? "manualMin" : "manualMax")), false),
            _ => default,
        };

    private static SheetSparklineStyle StyleOf(XElement group, XlsxPalette palette)
    {
        Colour series = Stated("colorSeries") ?? SheetSparklineReader.DefaultSeries;

        return new SheetSparklineStyle
        {
            Kind = Xlsx.Attribute(group, "type") switch
            {
                "column" => SheetSparklineKind.Column,
                "stacked" => SheetSparklineKind.WinLoss,
                _ => SheetSparklineKind.Line,
            },

            LineWeight = SheetSparklineReader.LineWeight(Xlsx.Double(Xlsx.Attribute(group, "lineWeight"))),
            Series = series,
            Axis = When("displayXAxis", "colorAxis", Colour.Black),
            Markers = When("markers", "colorMarkers", series),
            First = When("first", "colorFirst", series),
            Last = When("last", "colorLast", series),
            High = When("high", "colorHigh", series),
            Low = When("low", "colorLow", series),
            Negative = When("negative", "colorNegative", series),
        };

        Colour? When(string flag, string colour, Colour fallback)
            => Xlsx.Flag(group, flag) ? Stated(colour) ?? fallback : null;

        Colour? Stated(string colour)
            => palette.Read(group.Elements().FirstOrDefault(one => one.Name.LocalName == colour));
    }
}
