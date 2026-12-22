using XRay.Office.Core.Threading;

namespace XRay.Office.Spreadsheets.Layout;

/// <summary>What a sparkline draws for an empty cell.</summary>
internal enum SheetSparklineEmptyCells
{
    /// <summary>The value zero.</summary>
    Zero,

    /// <summary>Nothing.</summary>
    Gap,

    /// <summary>A value on the straight line between its neighbours.</summary>
    Span,
}

/// <summary>Where one end of a sparkline's scale comes from.</summary>
/// <param name="Stated">The value the group states, or null.</param>
/// <param name="IsGroup">Whether the group's sparklines share the end; each has its own otherwise.</param>
internal readonly record struct SheetSparklineScale(double? Stated, bool IsGroup);

/// <summary>What a group states about its sparklines, whatever format it was read from.</summary>
internal sealed record SheetSparklineGroup
{
    public required SheetSparklineStyle Style { get; init; }

    public SheetSparklineEmptyCells EmptyCells { get; init; }

    /// <summary>Whether the cells of hidden rows and columns are drawn too.</summary>
    public bool ShowsHidden { get; init; }

    public bool RightToLeft { get; init; }

    public SheetSparklineScale Minimum { get; init; }

    public SheetSparklineScale Maximum { get; init; }
}

/// <summary>A sheet a data range names.</summary>
/// <param name="Cells">What its cells hold.</param>
/// <param name="IsHidden">Whether the cell of a row and a column is hidden.</param>
internal sealed record SheetSparklineSource(SheetConditions.Sheet Cells, Func<int, int, bool> IsHidden);

/// <summary>One sparkline of a group: the cell it is drawn in and the cells it draws.</summary>
internal readonly record struct SheetSparklineCells(
    int Row, int Column, SheetSparklineSource Source, SheetRange Area);

/// <summary>Turns the groups of one sheet into the sparklines its cells hold.</summary>
internal sealed class SheetSparklineReader
{
    /// <summary>The most values one worksheet's sparklines are read for.</summary>
    /// <remarks>
    /// A range is a few characters and can name a million cells, so many sparklines over whole columns
    /// would cost far more than the file does. The ones past the budget are not drawn.
    /// </remarks>
    private const int ValueBudget = 1_000_000;

    private int _budget = ValueBudget;

    /// <summary>The colour of a series whose group states none.</summary>
    public static Core.Graphics.Colour DefaultSeries { get; } = Core.Graphics.Colour.FromRgb(0x376092);

    /// <summary>The sparklines read so far, keyed by the cell each is drawn in.</summary>
    public Dictionary<(int Row, int Column), SheetSparkline> Sparklines { get; } = [];

    /// <summary>The line weight a group states, or the default when it is out of range.</summary>
    /// <remarks>[MS-XLSX] 2.6.33 bounds the weight to 1584 points.</remarks>
    public static Core.Units.Length LineWeight(double? points)
        => Core.Units.Length.FromPoints(points is > 0 and <= 1584 ? points.Value : 0.75);

    /// <summary>Adds the sparklines of one group.</summary>
    public void Add(SheetSparklineGroup group, IEnumerable<SheetSparklineCells> sparklines)
    {
        List<((int Row, int Column) At, List<double?> Values)> read = [];
        foreach (SheetSparklineCells one in sparklines)
        {
            OfficeOperation.Poll();
            if (ValuesOf(one, group) is not { } values) continue;
            if (group.RightToLeft) values.Reverse();
            read.Add(((one.Row, one.Column), values));
        }

        double lowest = read.SelectMany(one => one.Values).Min() ?? 0;
        double highest = read.SelectMany(one => one.Values).Max() ?? 0;

        foreach (((int Row, int Column) at, List<double?> values) in read)
        {
            Sparklines[at] = new SheetSparkline(
                group.Style, values,
                group.Minimum.Stated ?? (group.Minimum.IsGroup ? lowest : values.Min() ?? 0),
                group.Maximum.Stated ?? (group.Maximum.IsGroup ? highest : values.Max() ?? 0));
        }
    }

    private List<double?>? ValuesOf(SheetSparklineCells one, SheetSparklineGroup group)
    {
        // One row or one column of cells, which is all a sparkline can be over.
        SheetRange area = one.Area;
        if (area.RowCount != 1 && area.ColumnCount != 1) return null;

        int count = Math.Max(area.RowCount, area.ColumnCount);
        if (count > _budget) return null;
        _budget -= count;

        List<double?> values = new(count);
        int previous = -1;
        for (int at = 0; at < count; at++)
        {
            int row = area.RowCount == 1 ? area.FirstRow : area.FirstRow + at;
            int column = area.RowCount == 1 ? area.FirstColumn + at : area.FirstColumn;
            if (!group.ShowsHidden && one.Source.IsHidden(row, column)) continue;

            SheetConditions.Value value = one.Source.Cells.At(row, column);
            if (value.IsError)
            {
                values.Add(null);
                continue;
            }

            if (value.IsBlank)
            {
                bool zero = group.EmptyCells == SheetSparklineEmptyCells.Zero;
                values.Add(zero ? 0 : null);
                if (zero) previous = values.Count - 1;
                continue;
            }

            // Text counts as zero, as it does in a chart.
            double number = value.Number is { } stated && double.IsFinite(stated) ? stated : 0;
            values.Add(number);

            if (group.EmptyCells == SheetSparklineEmptyCells.Span && previous >= 0)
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
}
