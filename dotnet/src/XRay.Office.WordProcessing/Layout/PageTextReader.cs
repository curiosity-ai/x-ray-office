using System.Text;

namespace XRay.Office.WordProcessing.Layout;

/// <summary>
/// Reads the text back off a laid-out page, in the document's order rather than from top to bottom.
/// </summary>
/// <remarks>
/// A page holds lines and tables in two lists, both pointing into one list of blocks; the blocks' order is
/// the reading order, and it holds across columns too. Floating frames and notes come after the flow they
/// are anchored in. Running heads and feet are left out: they are on every page and part of none.
/// </remarks>
internal static class PageTextReader
{
    /// <summary>One page's text, a paragraph to a line.</summary>
    public static string Read(LaidOutPage page, IReadOnlyList<PageBlock> blocks)
    {
        StringBuilder text = new();
        Append(text, page.Lines, page.Tables, blocks);
        foreach (PlacedFrame frame in page.Frames) Append(text, frame.Content);
        Append(text, page.Notes);
        return text.ToString();
    }

    private static void Append(StringBuilder text, PlacedFlow? flow)
    {
        if (flow is not null) Append(text, flow.Lines, flow.Tables, flow.Blocks);
    }

    private static void Append(
        StringBuilder text, IReadOnlyList<PlacedLine> lines, IReadOnlyList<PlacedTable> tables, IReadOnlyList<PageBlock> blocks)
    {
        Queue<(int Block, PlacedTable Table)> waiting = new(Positions(tables, blocks));

        for (int i = 0; i < lines.Count; i++)
        {
            PlacedLine line = lines[i];
            while (waiting.TryPeek(out (int Block, PlacedTable Table) next) && next.Block < line.ParagraphIndex)
            {
                Append(text, waiting.Dequeue().Table);
            }

            if (line.ParagraphIndex < 0 || line.ParagraphIndex >= blocks.Count
                || blocks[line.ParagraphIndex] is not PageParagraph paragraph)
            {
                continue;
            }

            if (line.StartsParagraph && paragraph.Label is { Text.Length: > 0 } label) text.Append(label.Text).Append(' ');

            // To the line's end and not only its visible end: the blank a line breaks at separates two words.
            int start = Math.Min(line.Box.Line.Start, paragraph.Text.Length);
            int end = Math.Clamp(line.Box.Line.End, start, paragraph.Text.Length);
            foreach (char character in paragraph.Text.AsSpan(start, end - start))
            {
                // The placeholder of a picture or a frame, which has no text at this place.
                if (character != Model.WritingParagraph.AnchorCharacter) text.Append(character);
            }

            if (i + 1 == lines.Count || lines[i + 1].ParagraphIndex != line.ParagraphIndex) text.Append('\n');
        }

        while (waiting.TryDequeue(out (int Block, PlacedTable Table) rest)) Append(text, rest.Table);
    }

    private static IEnumerable<(int Block, PlacedTable Table)> Positions(
        IReadOnlyList<PlacedTable> tables, IReadOnlyList<PageBlock> blocks)
    {
        if (tables.Count == 0) return [];

        Dictionary<PageBlock, int> at = new(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < blocks.Count; i++) at.TryAdd(blocks[i], i);

        return tables.Select(table => (at.GetValueOrDefault(table.Table, int.MaxValue), table)).OrderBy(static pair => pair.Item1);
    }

    private static void Append(StringBuilder text, PlacedTable table)
    {
        foreach (IGrouping<int, PlacedTableCell> row in table.Cells.GroupBy(static cell => cell.Row).OrderBy(static row => row.Key))
        {
            foreach (PlacedTableCell cell in row.OrderBy(static cell => cell.Cell.Column)) Append(text, cell.Content);
        }
    }
}
