using XRay.Office.Core.Documents;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.Spreadsheets.Layout;

namespace XRay.Office.Spreadsheets.Html;

/// <summary>A drawing's place in a sheet's HTML: how far from the corner of its cell, and how large, in pixels.</summary>
internal readonly record struct SheetHtmlDrawing(int Left, int Top, int Width, int Height, string? Description, IPage Picture);

/// <summary>
/// Finds the cell each drawing and sparkline of a sheet hangs off, for the HTML to put its picture there.
/// </summary>
/// <remarks>
/// A picture is placed from the corner of its own cell and not from the corner of the sheet, because a browser makes
/// a row taller than the file says when a text wraps further, and everything below it moves.
/// </remarks>
internal sealed class SheetHtmlDrawings
{
    /// <summary>Room round a drawing for the half of its outline that is outside it.</summary>
    private static readonly Length Margin = Length.FromTwips(30);

    private readonly Dictionary<(int Row, int Column), List<SheetHtmlDrawing>> _byCell = [];

    private SheetHtmlDrawings(SheetRange range) => Range = range;

    /// <summary>The cells to write: the used ones, and those the drawings reach over.</summary>
    public SheetRange Range { get; private set; }

    /// <summary>The drawings that hang off a cell.</summary>
    public IReadOnlyList<SheetHtmlDrawing> At(int row, int column)
        => _byCell.TryGetValue((row, column), out List<SheetHtmlDrawing>? drawings) ? drawings : [];

    /// <summary>The drawings of a sheet, or only its used range when none are wanted.</summary>
    public static SheetHtmlDrawings Of(SheetLayout sheet, bool wanted)
    {
        SheetHtmlDrawings result = new(sheet.UsedRange);
        if (!wanted) return result;

        // A pinned comment's box is left out: the cell carries the comment already.
        List<SheetDrawing> shown =
            [.. sheet.Drawings.Items.Where(static drawing => !drawing.IsHidden && drawing.NoteCell is null)];
        if (shown.Count > 0) result.Range = SheetDrawingArea.Extend(sheet.UsedRange, new SheetDrawings(shown), sheet.Grid);

        foreach (SheetDrawing drawing in shown) result.Add(sheet, drawing);
        foreach (((int row, int column), SheetSparkline sparkline) in sheet.Sparklines) result.Add(sheet, row, column, sparkline);

        return result;
    }

    private void Add(SheetLayout sheet, SheetDrawing drawing)
    {
        (long left, long top, long right, long bottom) = SheetDrawingBounds.Of(drawing, sheet.Grid);
        (long frameLeft, long frameTop, long frameRight, long frameBottom) = SheetDrawingBounds.Frame(drawing, sheet.Grid);
        if (right <= left && bottom <= top) return;

        DocSize size = new(
            Length.FromTwips(right - left) + Margin + Margin, Length.FromTwips(bottom - top) + Margin + Margin);
        DocRect frame = new(
            Length.FromTwips(frameLeft - left) + Margin, Length.FromTwips(frameTop - top) + Margin,
            Length.FromTwips(frameRight - frameLeft), Length.FromTwips(frameBottom - frameTop));

        Add(sheet, left - Margin.Twips, top - Margin.Twips, drawing.Description ?? drawing.Name,
            new Picture(size, sink => new SheetPageGraphics(sheet, 1).Draw(sink, drawing, frame, new DocRect(DocPoint.Origin, size))));
    }

    private void Add(SheetLayout sheet, int row, int column, SheetSparkline sparkline)
    {
        if (sheet.Grid.Rows.IsHidden(row) || sheet.Grid.Columns.IsHidden(column)) return;

        SheetRange block = sheet.Merges.Covering(row, column) ?? new SheetRange(column, row, column, row);
        DocSize size = new(
            sheet.Grid.Columns.TotalPrintedSize(block.FirstColumn, block.LastColumn),
            sheet.Grid.Rows.TotalPrintedSize(block.FirstRow, block.LastRow));
        if (size.Width <= Length.Zero || size.Height <= Length.Zero) return;

        Add((row, column), new SheetHtmlDrawing(
            0, 0, SheetHtmlWriter.ToPixel(size.Width), SheetHtmlWriter.ToPixel(size.Height), null,
            new Picture(size, sink => sparkline.Draw(new DocRect(DocPoint.Origin, size), 1, sink))));
    }

    private void Add(SheetLayout sheet, long left, long top, string? description, Picture picture)
    {
        (int column, long columnStart) = Find(sheet.Grid.Columns, left, Range.FirstColumn, Range.LastColumn);
        (int row, long rowStart) = Find(sheet.Grid.Rows, top, Range.FirstRow, Range.LastRow);

        // The cells a merge covers are not written, so what starts in one hangs off the cell that is.
        if (sheet.Merges.Covering(row, column) is { } merge)
        {
            columnStart -= sheet.Grid.Columns.TotalPrintedSize(merge.FirstColumn, column - 1).Twips;
            rowStart -= sheet.Grid.Rows.TotalPrintedSize(merge.FirstRow, row - 1).Twips;
            (row, column) = (merge.FirstRow, merge.FirstColumn);
        }

        Add((row, column), new SheetHtmlDrawing(
            Offset(left - columnStart), Offset(top - rowStart),
            SheetHtmlWriter.ToPixel(picture.Size.Width), SheetHtmlWriter.ToPixel(picture.Size.Height), description, picture));

        static int Offset(long twips) => Math.Sign(twips) * SheetHtmlWriter.ToPixel(Length.FromTwips(Math.Abs(twips)));
    }

    private void Add((int Row, int Column) cell, SheetHtmlDrawing drawing)
    {
        if (!_byCell.TryGetValue(cell, out List<SheetHtmlDrawing>? drawings)) _byCell[cell] = drawings = [];
        drawings.Add(drawing);
    }

    /// <summary>The last shown column or row that starts at or before an offset, and where it starts.</summary>
    private static (int Index, long Start) Find(SheetAxis axis, long offset, int first, int last)
    {
        long start = first <= 0 ? 0 : axis.TotalPrintedSize(0, first - 1).Twips;
        (int Index, long Start) found = (first, start);
        for (int at = first; at <= last && start <= offset; at++)
        {
            if (axis.IsHidden(at)) continue;
            found = (at, start);
            start += axis.PrintedSizeAt(at).Twips;
        }
        return found;
    }

    /// <summary>A page the size of one drawing.</summary>
    private sealed class Picture(DocSize size, Action<IDrawingSink> draw) : IPage
    {
        public int Index => 0;

        public DocSize Size => size;

        public string? Label => null;

        public void Draw(IDrawingSink sink)
        {
            sink.BeginPage(size);
            try
            {
                draw(sink);
            }
            finally
            {
                sink.EndPage();
            }
        }
    }
}
