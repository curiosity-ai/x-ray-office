namespace XRay.Office.WordProcessing.Layout;

/// <summary>
/// The empty paragraph a cell ends with behind a nested table.
/// </summary>
/// <remarks>
/// <para>
/// Word cannot end a cell with a table, so every nested one is followed by an empty paragraph whether or not
/// the author put one there. Writer keeps it a twip tall and without spacing: <c>SwTextNode::IsCollapse</c>
/// (<c>sw/source/core/layout/calcmove.cxx</c>:1088-1107) asks for no text, no anchored object, the end of a
/// table before it and the end of the cell after it, under <c>COLLAPSE_EMPTY_CELL_PARA</c>, which both the
/// binary and the OOXML/RTF import set and an ODF document states.
/// </para>
/// <para>
/// The same rule was measured on DOCX (<c>dotnet/probes/words-r44/header-row-mutations.py</c>): a table then
/// one empty paragraph drops it, a paragraph with text stays, two empty paragraphs both stay because the
/// last follows a paragraph, and an empty one before the table stays.
/// </para>
/// </remarks>
internal static class NestedTableFiller
{
    /// <summary>Removes a cell's last block when it is that paragraph.</summary>
    public static void Drop(List<PageBlock> cell)
    {
        ArgumentNullException.ThrowIfNull(cell);

        if (cell.Count < 2) return;
        if (cell[^1] is not PageParagraph last || cell[^2] is not PageTable) return;
        if (last.Text.Length > 0 || last.Frames.Count > 0 || last.Notes.Count > 0) return;

        cell.RemoveAt(cell.Count - 1);
    }
}
