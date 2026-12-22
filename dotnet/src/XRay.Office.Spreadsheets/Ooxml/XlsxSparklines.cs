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
/// values are the cells' stored results.
/// </para>
/// <para>
/// A scale is each sparkline's own, the whole group's, or stated (<c>minAxisType</c>,
/// <c>maxAxisType</c>). LibreOffice reads the second and draws it as the first. A <c>dateAxis</c> is not
/// followed, by either: the values are drawn at equal distances.
/// </para>
/// </remarks>
internal static class XlsxSparklines
{
    /// <summary>The most values one worksheet's sparklines are read for.</summary>
    /// <remarks>
    /// A range is a few characters and can name a million cells, so many sparklines over whole columns
    /// would cost far more than the file does. The ones past the budget are not drawn.
    /// </remarks>
    private const int ValueBudget = 1_000_000;

    /// <summary>The colour of a series whose group states none.</summary>
    private static readonly Colour DefaultSeries = Colour.FromRgb(0x376092);

    /// <summary>A worksheet a range names: what its cells hold and which of them are hidden.</summary>
    /// <param name="Cells">The cells.</param>
    /// <param name="IsHidden">Whether a cell's row or column is hidden.</param>
    public sealed record Source(SheetConditions.Sheet Cells, Func<int, int, bool> IsHidden)
    {
        /// <summary>Reads the worksheet's values and hidden rows and columns.</summary>
        public static Source Read(XElement worksheet, XlsxSharedStrings shared)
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
            return new Source(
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
    }

    /// <summary>Reads the sparklines, keyed by the cell each is drawn in.</summary>
    /// <param name="worksheet">The worksheet part's root.</param>
    /// <param name="sheetName">The sheet's own name, for a range that names none.</param>
    /// <param name="palette">The workbook's colours.</param>
    /// <param name="source">Finds a worksheet by its name.</param>
    public static IReadOnlyDictionary<(int Row, int Column), SheetSparkline> Read(
        XElement? worksheet, string sheetName, XlsxPalette palette, Func<string, Source?> source)
    {
        Dictionary<(int Row, int Column), SheetSparkline> sparklines = [];
        XElement? extensions = Xlsx.Child(worksheet, "extLst");
        if (extensions is null) return sparklines;

        int budget = ValueBudget;
        foreach (XElement group in extensions.Descendants().Where(one => one.Name.LocalName == "sparklineGroup"))
        {
            OfficeOperation.Poll();
            SheetSparklineStyle style = StyleOf(group, palette);
            string empty = Xlsx.Attribute(group, "displayEmptyCellsAs") ?? "zero";
            bool hidden = Xlsx.Flag(group, "displayHidden");
            bool reversed = Xlsx.Flag(group, "rightToLeft");

            List<((int Row, int Column) At, List<double?> Values)> read = [];
            foreach (XElement one in group.Descendants().Where(one => one.Name.LocalName == "sparkline"))
            {
                OfficeOperation.Poll();
                string? range = one.Elements().FirstOrDefault(part => part.Name.LocalName == "f")?.Value;
                string? target = one.Elements().FirstOrDefault(part => part.Name.LocalName == "sqref")?.Value;
                if (range is null
                    || !SheetAddress.TryParseRange(target?.Trim(), out SheetRange cell)
                    || cell.RowCount != 1 || cell.ColumnCount != 1)
                {
                    continue;
                }

                if (ValuesOf(range, sheetName, source, empty, hidden, ref budget) is not { } values) continue;
                if (reversed) values.Reverse();
                read.Add(((cell.FirstRow, cell.FirstColumn), values));
            }

            Scale minimum = ScaleOf(group, "min");
            Scale maximum = ScaleOf(group, "max");
            double lowest = read.SelectMany(one => one.Values).Min() ?? 0;
            double highest = read.SelectMany(one => one.Values).Max() ?? 0;

            foreach (((int Row, int Column) at, List<double?> values) in read)
            {
                sparklines[at] = new SheetSparkline(
                    style, values,
                    minimum.Stated ?? (minimum.IsGroup ? lowest : values.Min() ?? 0),
                    maximum.Stated ?? (maximum.IsGroup ? highest : values.Max() ?? 0));
            }
        }

        return sparklines;
    }

    private static List<double?>? ValuesOf(
        string range, string sheetName, Func<string, Source?> source, string empty, bool hidden, ref int budget)
    {
        int mark = range.LastIndexOf('!');
        string name = mark < 0 ? sheetName : range[..mark].Trim();
        if (name.Length > 1 && name[0] == '\'' && name[^1] == '\'')
            name = name[1..^1].Replace("''", "'", StringComparison.Ordinal);

        // One row or one column of cells, which is all a sparkline can be over.
        if (!SheetAddress.TryParseRange(range[(mark + 1)..].Trim(), out SheetRange area)
            || (area.RowCount != 1 && area.ColumnCount != 1)
            || source(name) is not { } sheet)
        {
            return null;
        }

        int count = Math.Max(area.RowCount, area.ColumnCount);
        if (count > budget) return null;
        budget -= count;

        List<double?> values = new(count);
        int previous = -1;
        for (int at = 0; at < count; at++)
        {
            int row = area.RowCount == 1 ? area.FirstRow : area.FirstRow + at;
            int column = area.RowCount == 1 ? area.FirstColumn + at : area.FirstColumn;
            if (!hidden && sheet.IsHidden(row, column)) continue;

            SheetConditions.Value value = sheet.Cells.At(row, column);
            if (value.IsError)
            {
                values.Add(null);
                continue;
            }

            if (value.IsBlank)
            {
                values.Add(empty == "zero" ? 0 : null);
                if (empty == "zero") previous = values.Count - 1;
                continue;
            }

            // Text counts as zero, as it does in a chart.
            double number = value.Number is { } stated && double.IsFinite(stated) ? stated : 0;
            values.Add(number);

            if (empty == "span" && previous >= 0)
            {
                double from = values[previous] ?? 0;
                int steps = values.Count - 1 - previous;
                for (int step = 1; step < steps; step++)
                    values[previous + step] = from + ((number - from) * step / steps);
            }

            previous = values.Count - 1;
        }

        return values;
    }

    private readonly record struct Scale(double? Stated, bool IsGroup);

    private static Scale ScaleOf(XElement group, string end)
        => Xlsx.Attribute(group, end + "AxisType") switch
        {
            "group" => new Scale(null, true),
            "custom" => new Scale(
                Xlsx.Double(Xlsx.Attribute(group, end is "min" ? "manualMin" : "manualMax")), false),
            _ => new Scale(null, false),
        };

    private static SheetSparklineStyle StyleOf(XElement group, XlsxPalette palette)
    {
        Colour series = Stated("colorSeries") ?? DefaultSeries;
        double weight = Xlsx.Double(Xlsx.Attribute(group, "lineWeight")) ?? 0.75;

        return new SheetSparklineStyle
        {
            Kind = Xlsx.Attribute(group, "type") switch
            {
                "column" => SheetSparklineKind.Column,
                "stacked" => SheetSparklineKind.WinLoss,
                _ => SheetSparklineKind.Line,
            },

            // [MS-XLSX] 2.6.33 bounds the weight to 1584 points.
            LineWeight = Length.FromPoints(weight is > 0 and <= 1584 ? weight : 0.75),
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
