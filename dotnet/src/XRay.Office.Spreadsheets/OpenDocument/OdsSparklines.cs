using System.Xml.Linq;
using XRay.Office.Core.Extraction;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Threading;
using XRay.Office.OpenDocument;
using XRay.Office.Spreadsheets.Layout;

namespace XRay.Office.Spreadsheets.OpenDocument;

/// <summary>
/// Reads the sparklines LibreOffice writes into a table, <c>calcext:sparkline-groups</c>.
/// </summary>
/// <remarks>
/// <para>
/// Not part of OpenDocument: the names are LibreOffice's own, read by
/// <c>sc/source/filter/xml/SparklineGroupsImportContext.cxx</c> and written by
/// <c>SparklineGroupsExport.cxx</c> beside it. The attributes are <c>x14:sparklineGroup</c>'s by other
/// names. A theme colour is written as a child too, whose resolved colour is the attribute.
/// </para>
/// <para>
/// LibreOffice loses a data range on a sheet that comes later in the file, because it parses the range
/// before that sheet exists. The file states it and it is drawn here.
/// </para>
/// </remarks>
internal static class OdsSparklines
{
    /// <summary>Gives each sheet the sparklines its table states.</summary>
    /// <param name="body">The spreadsheet element.</param>
    /// <param name="sheets">Its tables' layouts, in file order.</param>
    public static void Read(XElement body, IReadOnlyList<SheetLayout> sheets)
    {
        Dictionary<string, SheetSparklineSource?> sources = new(StringComparer.OrdinalIgnoreCase);
        int at = -1;
        foreach (XElement table in body.Elements(XName.Get("table", OdfNamespaces.Table)))
        {
            at++;
            if (table.Element(XName.Get("sparkline-groups", OdfNamespaces.CalcExt)) is not { } groups) continue;

            SheetSparklineReader reader = new();
            foreach (XElement group in groups.Elements(XName.Get("sparkline-group", OdfNamespaces.CalcExt)))
            {
                OfficeOperation.Poll();
                reader.Add(ReadGroup(group), CellsOf(group, sheets[at].Name));
            }

            sheets[at].Sparklines = reader.Sparklines;
        }

        IEnumerable<SheetSparklineCells> CellsOf(XElement group, string own)
        {
            foreach (XElement one in group.Descendants(XName.Get("sparkline", OdfNamespaces.CalcExt)))
            {
                OfficeOperation.Poll();
                // Only the first area is drawn (`rRangeList[0]`, SparklineRenderer.hxx).
                string? data = SheetAddress.SplitList(Attribute(one, "data-range"), ' ').FirstOrDefault();
                if (data is null
                    || !SheetAddress.TryParseCell(Attribute(one, "cell-address"), out int column, out int row)
                    || column < 0 || row < 0
                    || !SheetAddress.TryParseRange(data, out SheetRange area)
                    || Source(SheetNameOf(data) ?? own) is not { } source)
                {
                    continue;
                }

                yield return new SheetSparklineCells(row, column, source, area);
            }
        }

        SheetSparklineSource? Source(string name)
        {
            if (sources.TryGetValue(name, out SheetSparklineSource? known)) return known;

            SheetLayout? sheet = sheets.FirstOrDefault(
                one => string.Equals(one.Name, name, StringComparison.OrdinalIgnoreCase));
            return sources[name] = sheet is null
                ? null
                : new SheetSparklineSource(
                    ReadValues(sheet.Cells),
                    (row, column) => sheet.Grid.Rows.IsHidden(row) || sheet.Grid.Columns.IsHidden(column));
        }
    }

    private static SheetSparklineGroup ReadGroup(XElement group)
    {
        Colour series = Stated("color-series") ?? SheetSparklineReader.DefaultSeries;
        return new SheetSparklineGroup
        {
            Style = new SheetSparklineStyle
            {
                Kind = Attribute(group, "type") switch
                {
                    "column" => SheetSparklineKind.Column,
                    "stacked" => SheetSparklineKind.WinLoss,
                    _ => SheetSparklineKind.Line,
                },
                LineWeight = SheetSparklineReader.LineWeight(
                    OdfValue.ParseLength(Attribute(group, "line-width"))?.Points),
                Series = series,
                Axis = When("display-x-axis", "color-axis", Colour.Black),
                Markers = When("markers", "color-markers", series),
                First = When("first", "color-first", series),
                Last = When("last", "color-last", series),
                High = When("high", "color-high", series),
                Low = When("low", "color-low", series),
                Negative = When("negative", "color-negative", series),
            },
            EmptyCells = Attribute(group, "display-empty-cells-as") switch
            {
                "gap" => SheetSparklineEmptyCells.Gap,
                "span" => SheetSparklineEmptyCells.Span,
                _ => SheetSparklineEmptyCells.Zero,
            },
            ShowsHidden = Flag("display-hidden"),
            RightToLeft = Flag("right-to-left"),
            Minimum = ScaleOf("min"),
            Maximum = ScaleOf("max"),
        };

        bool Flag(string name) => OdfValue.ParseBoolean(Attribute(group, name)) == true;

        Colour? When(string flag, string colour, Colour fallback) => Flag(flag) ? Stated(colour) ?? fallback : null;

        Colour? Stated(string name)
            => OdfValue.ParseColour(Attribute(group, name)) is { A: 255 } colour ? colour : null;

        SheetSparklineScale ScaleOf(string end) => Attribute(group, end + "-axis-type") switch
        {
            "group" => new SheetSparklineScale(null, true),
            "custom" when OdfValue.ParseDouble(Attribute(group, "manual-" + end)) is { } stated
                && double.IsFinite(stated) => new SheetSparklineScale(stated, false),
            _ => default,
        };
    }

    private static string? Attribute(XElement element, string name)
        => element.Attribute(XName.Get(name, OdfNamespaces.CalcExt))?.Value;

    /// <summary>The sheet a range names, <c>Data</c> of <c>$Data.$A$1:$Data.$C$1</c>, or null for none.</summary>
    private static string? SheetNameOf(string range)
    {
        ReadOnlySpan<char> text = range.AsSpan().Trim();
        if (text.StartsWith("$")) text = text[1..];

        if (!text.StartsWith("'"))
        {
            int colon = text.IndexOf(':');
            int dot = (colon < 0 ? text : text[..colon]).LastIndexOf('.');
            return dot > 0 ? text[..dot].ToString() : null;
        }

        for (int at = 1; at < text.Length; at++)
        {
            if (text[at] != '\'') continue;
            if (at + 1 < text.Length && text[at + 1] == '\'') at++;
            else return text[1..at].ToString().Replace("''", "'", StringComparison.Ordinal);
        }

        return null;
    }

    /// <summary>What a sheet's cells hold, as the numbers a chart takes them for.</summary>
    private static SheetConditions.Sheet ReadValues(ContentTable? table)
    {
        SheetConditions.Sheet sheet = new();
        if (table is null) return sheet;

        foreach (ContentTableRow row in table.Children.OfType<ContentTableRow>())
        {
            OfficeOperation.Poll();
            foreach (ContentTableCell cell in row.Children.OfType<ContentTableCell>())
            {
                sheet.Set(cell.Row, cell.Column, cell.Value switch
                {
                    null => SheetConditions.Value.Blank,
                    double number => SheetConditions.Value.OfNumber(number),
                    bool flag => SheetConditions.Value.OfNumber(flag ? 1 : 0),
                    CellError => SheetConditions.Value.Error,
                    DateTime moment => SheetConditions.Value.OfNumber(
                        (moment - new DateTime(1899, 12, 30)).TotalDays),
                    TimeSpan time => SheetConditions.Value.OfNumber(time.TotalDays),
                    _ => SheetConditions.Value.OfText(string.Empty),
                });
            }
        }

        return sheet;
    }
}
