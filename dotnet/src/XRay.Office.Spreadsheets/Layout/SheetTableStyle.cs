using XRay.Office.Core.Graphics;

namespace XRay.Office.Spreadsheets.Layout;

/// <summary>The part of a table one formatting element of its style covers.</summary>
/// <remarks>
/// In ascending priority, which is the order ECMA-376 18.8.83 lists them to be applied in: a later
/// part's property replaces an earlier one's.
/// </remarks>
internal enum SheetTablePart
{
    WholeTable,
    FirstColumnStripe,
    SecondColumnStripe,
    FirstRowStripe,
    SecondRowStripe,
    LastColumn,
    FirstColumn,
    HeaderRow,
    TotalRow,
    FirstHeaderCell,
    LastHeaderCell,
    FirstTotalCell,
    LastTotalCell,
}

/// <summary>What one element of a table style states. A null property is one it does not state.</summary>
/// <param name="Text">The font half.</param>
/// <param name="Background">The fill.</param>
/// <param name="Left">The line at the left end of the part, not of every cell in it.</param>
/// <param name="Right">The line at its right end.</param>
/// <param name="Top">The line above it.</param>
/// <param name="Bottom">The line below it.</param>
/// <param name="Vertical">The line between two columns inside the part.</param>
/// <param name="Horizontal">The line between two rows inside it.</param>
/// <param name="StripeSize">How many rows or columns one stripe spans.</param>
internal sealed record SheetTableElement(
    SheetConditionalText Text,
    Colour? Background,
    SheetBorder? Left = null,
    SheetBorder? Right = null,
    SheetBorder? Top = null,
    SheetBorder? Bottom = null,
    SheetBorder? Vertical = null,
    SheetBorder? Horizontal = null,
    int StripeSize = 1);

/// <summary>
/// One table on a sheet with the style it is drawn in.
/// </summary>
/// <remarks>
/// <para>
/// A table's look is stated by no cell of the workbook: the cells carry their own format, usually
/// nothing but the default, and the style goes <em>under</em> it. The parts overlap, and a
/// property is taken from the part of the highest priority that states it (ECMA-376 18.8.83), so a
/// header row that states only a fill still takes its font from the whole table.
/// </para>
/// <para>
/// <strong>Where this differs from the reference on purpose.</strong> Calc 26.8 has the same feature
/// (<c>sc/source/core/data/tablestyle.cxx</c>) with a few simplifications of its own: it takes a
/// cell's whole font from one part and its four edges from one part, it draws a part's <c>left</c> and
/// <c>right</c> at every cell of it rather than at its ends, and it asks whether a cell's colour is
/// <em>black</em> where the question is whether it is the default one, so a workbook whose default
/// font is grey keeps grey labels on a dark header. The file's own definition is followed instead.
/// </para>
/// <para>
/// Evaluated on demand rather than spread over the cells: a table may state the whole sheet as
/// its range.
/// </para>
/// </remarks>
internal sealed class SheetTableStyle
{
    private static readonly int PartCount = Enum.GetValues<SheetTablePart>().Length;

    private readonly SheetTableElement?[] _elements = new SheetTableElement?[PartCount];

    /// <summary>The range the table covers, its header and total rows included.</summary>
    public required SheetRange Range { get; init; }

    /// <summary>Whether the first row is a header.</summary>
    public bool HasHeader { get; init; }

    /// <summary>Whether the last row holds the totals.</summary>
    public bool HasTotals { get; init; }

    /// <summary>Whether the first column is set apart.</summary>
    public bool ShowsFirstColumn { get; init; }

    /// <summary>Whether the last column is set apart.</summary>
    public bool ShowsLastColumn { get; init; }

    /// <summary>Whether the rows are banded.</summary>
    public bool ShowsRowStripes { get; init; }

    /// <summary>Whether the columns are banded.</summary>
    public bool ShowsColumnStripes { get; init; }

    /// <summary>
    /// The rows the table's filter hides, ascending: a band is counted in the rows that show.
    /// </summary>
    public IReadOnlyList<int> FilteredRows { get; init; } = [];

    /// <summary>Whether any part states anything.</summary>
    public bool IsEmpty => Array.TrueForAll(_elements, static element => element is null);

    /// <summary>States one part.</summary>
    public void Set(SheetTablePart part, SheetTableElement element) => _elements[(int)part] = element;

    /// <summary>Whether a cell is in the table.</summary>
    public bool Contains(int row, int column)
        => row >= Range.FirstRow && row <= Range.LastRow
           && column >= Range.FirstColumn && column <= Range.LastColumn;

    /// <summary>A cell's fill and edges with the table's laid under what the cell states itself.</summary>
    /// <remarks>
    /// "No fill" on the cell is not a fill, so it does not hide the table's: that is what
    /// clearing a table cell's fill does in the program that wrote the file.
    /// </remarks>
    public SheetCellDecoration Under(SheetCellDecoration stated, int row, int column)
    {
        Colour? background = stated.Background;
        SheetBorder left = stated.Borders.Left;
        SheetBorder right = stated.Borders.Right;
        SheetBorder top = stated.Borders.Top;
        SheetBorder bottom = stated.Borders.Bottom;

        for (int at = PartCount - 1; at >= 0; at--)
        {
            if (_elements[at] is not { } element) continue;
            if (!Covers((SheetTablePart)at, row, column, out Ends ends)) continue;

            background ??= element.Background;
            if (left.IsNone) left = (ends.Left ? element.Left : element.Vertical) ?? left;
            if (right.IsNone) right = (ends.Right ? element.Right : element.Vertical) ?? right;
            if (top.IsNone) top = (ends.Top ? element.Top : element.Horizontal) ?? top;
            if (bottom.IsNone) bottom = (ends.Bottom ? element.Bottom : element.Horizontal) ?? bottom;
        }

        return new SheetCellDecoration(background, new SheetCellBorders(left, right, top, bottom));
    }

    /// <summary>A cell's text format with the table's laid under what the cell states itself.</summary>
    /// <remarks>
    /// A cell always carries a whole font, so what it states <em>itself</em> is what differs from the
    /// workbook's default one. That is asked per property: a cell whose font is only bold still
    /// takes the header's white.
    /// </remarks>
    /// <param name="stated">What the cell resolves to.</param>
    /// <param name="normal">The workbook's <c>Normal</c> style.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    public SheetCellFormat Under(SheetCellFormat stated, SheetCellFormat normal, int row, int column)
    {
        SheetConditionalText text = default;

        for (int at = PartCount - 1; at >= 0; at--)
        {
            if (_elements[at] is not { } element || element.Text.IsNone) continue;
            if (!Covers((SheetTablePart)at, row, column, out _)) continue;

            text = new SheetConditionalText
            {
                Colour = text.Colour ?? element.Text.Colour,
                FontWeight = text.FontWeight ?? element.Text.FontWeight,
                IsItalic = text.IsItalic ?? element.Text.IsItalic,
                IsStruckThrough = text.IsStruckThrough ?? element.Text.IsStruckThrough,
                Underline = text.Underline ?? element.Text.Underline,
            };
        }

        if (text.IsNone) return stated;

        return stated with
        {
            Colour = stated.Colour == normal.Colour ? text.Colour ?? stated.Colour : stated.Colour,
            FontWeight = stated.FontWeight == normal.FontWeight
                ? text.FontWeight ?? stated.FontWeight
                : stated.FontWeight,
            IsItalic = stated.IsItalic == normal.IsItalic
                ? text.IsItalic ?? stated.IsItalic
                : stated.IsItalic,
            IsStruckThrough = stated.IsStruckThrough == normal.IsStruckThrough
                ? text.IsStruckThrough ?? stated.IsStruckThrough
                : stated.IsStruckThrough,
            Underline = stated.Underline == normal.Underline
                ? text.Underline ?? stated.Underline
                : stated.Underline,
        };
    }

    /// <summary>Which ends of a part a cell sits at.</summary>
    private readonly record struct Ends(bool Left, bool Right, bool Top, bool Bottom);

    /// <summary>Whether a part covers a cell, and which of the part's ends the cell is at.</summary>
    private bool Covers(SheetTablePart part, int row, int column, out Ends ends)
    {
        bool firstColumn = column == Range.FirstColumn;
        bool lastColumn = column == Range.LastColumn;
        bool header = HasHeader && row == Range.FirstRow;
        bool total = HasTotals && row == Range.LastRow && !header;
        bool top = row == Range.FirstRow;
        bool bottom = row == Range.LastRow;

        switch (part)
        {
            case SheetTablePart.WholeTable:
                ends = new Ends(firstColumn, lastColumn, top, bottom);
                return true;

            case SheetTablePart.HeaderRow:
                ends = new Ends(firstColumn, lastColumn, true, true);
                return header;

            case SheetTablePart.TotalRow:
                ends = new Ends(firstColumn, lastColumn, true, true);
                return total;

            case SheetTablePart.FirstHeaderCell:
                ends = new Ends(true, true, true, true);
                return header && firstColumn;

            case SheetTablePart.LastHeaderCell:
                ends = new Ends(true, true, true, true);
                return header && lastColumn;

            case SheetTablePart.FirstTotalCell:
                ends = new Ends(true, true, true, true);
                return total && firstColumn;

            case SheetTablePart.LastTotalCell:
                ends = new Ends(true, true, true, true);
                return total && lastColumn;

            case SheetTablePart.FirstColumn:
                ends = new Ends(true, true, top, bottom);
                return ShowsFirstColumn && firstColumn;

            case SheetTablePart.LastColumn:
                ends = new Ends(true, true, top, bottom);
                return ShowsLastColumn && lastColumn;
        }

        ends = default;
        if (header || total) return false;

        int firstBody = Range.FirstRow + (HasHeader ? 1 : 0);
        int lastBody = Range.LastRow - (HasTotals ? 1 : 0);

        bool byRow = part is SheetTablePart.FirstRowStripe or SheetTablePart.SecondRowStripe;
        if (byRow ? !ShowsRowStripes : !ShowsColumnStripes) return false;

        int first = Size(byRow ? SheetTablePart.FirstRowStripe : SheetTablePart.FirstColumnStripe);
        int second = Size(byRow ? SheetTablePart.SecondRowStripe : SheetTablePart.SecondColumnStripe);
        int position = byRow
            ? row - firstBody - FilteredBetween(firstBody, row)
            : column - Range.FirstColumn;

        int within = (int)(position % ((long)first + second));
        bool inFirst = within < first;
        if (inFirst != (part is SheetTablePart.FirstRowStripe or SheetTablePart.FirstColumnStripe))
            return false;

        bool starts = within == (inFirst ? 0 : first);
        bool finishes = within == (inFirst ? first : first + second) - 1;

        ends = byRow
            ? new Ends(firstColumn, lastColumn, starts, finishes || row == lastBody)
            : new Ends(starts, finishes || lastColumn, row == firstBody, row == lastBody);
        return true;
    }

    /// <summary>How many rows or columns a stripe spans: one for a stripe the style leaves out.</summary>
    private int Size(SheetTablePart part) => Math.Clamp(_elements[(int)part]?.StripeSize ?? 1, 1, 9);

    /// <summary>How many of the filtered rows lie in <c>[first, row)</c>.</summary>
    private int FilteredBetween(int first, int row)
        => FilteredRows.Count == 0 ? 0 : Below(row) - Below(first);

    private int Below(int row)
    {
        int low = 0;
        int high = FilteredRows.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (FilteredRows[middle] < row) low = middle + 1;
            else high = middle;
        }

        return low;
    }
}
