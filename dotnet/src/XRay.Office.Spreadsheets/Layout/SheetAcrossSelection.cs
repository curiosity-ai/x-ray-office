using XRay.Office.Core.Extraction;

namespace XRay.Office.Spreadsheets.Layout;

/// <summary>
/// The blocks "centre across selection" and "fill" make of a filled cell and the empty ones after it.
/// </summary>
/// <remarks>
/// <para>
/// A cell aligned either way is laid out over itself and every following empty cell of its row that
/// states the same alignment, which is what makes it look merged without being so. Both Excel importers
/// in LibreOffice turn the run into a merge (<c>SheetDataBuffer::setCellFormat</c>,
/// <c>sc/source/filter/oox/sheetdatabuffer.cxx:768-782</c>, and <c>XclImpXFRangeBuffer::SetXF</c>,
/// <c>sc/source/filter/excel/xistyle.cxx:1913-1941</c>) and nothing else in Calc knows of it.
/// </para>
/// <para>
/// Kept to the layout. The content tree keeps its separate cells, because that is what the file holds.
/// </para>
/// </remarks>
internal static class SheetAcrossSelection
{
    /// <summary>The stated merges and the blocks made here.</summary>
    /// <param name="table">The sheet's cells.</param>
    /// <param name="formats">Their formats, which hold the empty ones too.</param>
    /// <param name="merges">The merges the file states, which win over a run that reaches one.</param>
    public static IReadOnlyList<SheetRange> Join(
        ContentTable table, SheetCellFormats formats, IReadOnlyList<SheetRange> merges)
    {
        Dictionary<(int Row, int Column), SheetHorizontalAlignment> spanning = [];
        foreach ((int row, int column, SheetCellFormat format) in formats.Cells)
        {
            if (format.SpansEmptyCells) spanning[(row, column)] = format.Horizontal;
        }

        if (spanning.Count < 2) return merges;

        SheetMerges stated = SheetMerges.Build(merges);
        HashSet<(int Row, int Column)> filled = [];
        foreach (ContentTableRow row in table.Children.OfType<ContentTableRow>())
        {
            foreach (ContentTableCell cell in row.Children.OfType<ContentTableCell>())
            {
                if (!SheetTextLayout.IsAvailable(cell)) filled.Add((cell.Row, cell.Column));
            }
        }

        List<SheetRange> joined = [];
        foreach (((int row, int column), SheetHorizontalAlignment alignment) in spanning)
        {
            if (!filled.Contains((row, column)) || stated.Covering(row, column) is not null) continue;

            int last = column;
            while (spanning.TryGetValue((row, last + 1), out SheetHorizontalAlignment next)
                   && next == alignment
                   && !filled.Contains((row, last + 1))
                   && stated.Covering(row, last + 1) is null)
            {
                last++;
            }

            if (last > column) joined.Add(new SheetRange(column, row, last, row));
        }

        if (joined.Count == 0) return merges;

        joined.Sort((a, b) => (a.FirstRow, a.FirstColumn).CompareTo((b.FirstRow, b.FirstColumn)));
        return [.. merges, .. joined];
    }
}
