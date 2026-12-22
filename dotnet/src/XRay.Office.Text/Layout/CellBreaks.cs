using System.Globalization;
using XRay.Office.Core.Units;

namespace XRay.Office.Text.Layout;

/// <summary>
/// A stretch of a paragraph that is one unbreakable portion, and that breaks between
/// <em>characters</em> only when it is wider than a whole line.
/// </summary>
/// <remarks>
/// <para>
/// EditEngine's field. <c>ImpEditEngine::CreateLines</c>' <c>EE_FEATURE_FIELD</c> branch
/// (<c>editeng/source/editeng/impedit3.cxx</c>) makes a field one portion whatever its length and
/// never offers its text to the break iterator, so four things follow:
/// </para>
/// <list type="bullet">
///   <item><description>A field that does not fit the rest of its line moves whole to the next one,
///   whatever stands in front of it and whatever blanks it holds itself.</description></item>
///   <item><description>A field wider than the line it starts is filled to the cell
///   (<c>CharacterIteratorMode::SKIPCELL</c>, a grapheme cluster), every sub-line against that
///   line's own width.</description></item>
///   <item><description>Nothing follows such a field on its last sub-line: the text behind it
///   starts a line of its own.</description></item>
///   <item><description>Text glued to a field that fits may still leave it, because the field's end
///   is where one portion stops and the next begins.</description></item>
/// </list>
/// <para>
/// That is the state since upstream ea13a92b008 (tdf#159861, in 26.8.4), which reverted the
/// tdf#154248 rule 26.2 to 26.8.3 followed: there a field filled whatever room was left on its line
/// and the text after it carried on behind its last sub-line. Measured on 26.8.4.1 against 26.8.3.1
/// over the variants <c>CellBreakTests</c> pins.
/// </para>
/// <para>
/// A <c>text:a</c> in a draw shape's text is a field, because <c>txtparai.cxx</c>:1352-1370 picks
/// <c>XMLUrlFieldImportContext</c> whenever the cursor has no <c>HyperLinkURL</c> property, which is
/// every Draw and Impress text; an <c>a:hlinkClick</c> run is one by <c>textrun.cxx</c>:149-157.
/// </para>
/// </remarks>
/// <param name="Start">The stretch's first character.</param>
/// <param name="Length">How many characters it covers.</param>
public readonly record struct CellBrokenSpan(int Start, int Length)
{
    /// <summary>One past the stretch's last character.</summary>
    public int End => Start + Length;

    /// <summary>
    /// Whether a line ending at <paramref name="index"/> would break <em>inside</em> the stretch.
    /// </summary>
    /// <remarks>
    /// Strictly inside: a break at the stretch's own start or end is an ordinary one, and a line that
    /// begins there is not one the field spilled onto.
    /// </remarks>
    public bool BreaksInside(int index) => index > Start && index < End;
}

/// <summary>
/// What a <see cref="CellBrokenSpan"/> does to a paragraph's break opportunities.
/// </summary>
internal static class CellBreaks
{
    /// <summary>Whether any of the stretches breaks strictly inside itself at an index.</summary>
    public static bool BreaksInside(IReadOnlyList<CellBrokenSpan>? spans, int index)
    {
        if (spans is null) return false;

        foreach (CellBrokenSpan span in spans)
        {
            if (span.BreaksInside(index)) return true;
        }

        return false;
    }

    /// <summary>The stretch a character belongs to, or null.</summary>
    public static CellBrokenSpan? SpanAt(IReadOnlyList<CellBrokenSpan>? spans, int index)
    {
        if (spans is null) return null;

        foreach (CellBrokenSpan span in spans)
        {
            if (index >= span.Start && index < span.End) return span;
        }

        return null;
    }

    /// <summary>
    /// The paragraph's break opportunities with those inside a stretch taken out and every stretch's
    /// own start and end put in.
    /// </summary>
    /// <remarks>
    /// The start is what leaves an opening bracket at the end of the line when the link behind it
    /// moves down, where the language offers no break; the end is what lets glued text do the same
    /// on the other side. Both are portion boundaries to EditEngine, not breaks the iterator found.
    /// </remarks>
    /// <param name="opportunities">What the break iterator offered, ascending.</param>
    /// <param name="spans">The stretches.</param>
    /// <param name="textLength">The paragraph's length.</param>
    public static IReadOnlyList<int> Merge(
        IReadOnlyList<int> opportunities, IReadOnlyList<CellBrokenSpan> spans, int textLength)
    {
        ArgumentNullException.ThrowIfNull(opportunities);
        ArgumentNullException.ThrowIfNull(spans);

        SortedSet<int> merged = [];
        foreach (int at in opportunities)
        {
            if (!BreaksInside(spans, at)) merged.Add(at);
        }

        foreach (CellBrokenSpan span in spans)
        {
            if (span.Start > 0 && span.Start < textLength) merged.Add(span.Start);
            if (span.End > 0 && span.End < textLength) merged.Add(span.End);
        }

        return [.. merged];
    }

    /// <summary>
    /// Where a line of a stretch wider than its line ends: after the last cell that fits, and after
    /// the first whatever it measures.
    /// </summary>
    /// <remarks>
    /// Cells are grapheme clusters, so a surrogate pair, a combining sequence and a regional-indicator
    /// pair are never split.
    /// </remarks>
    /// <param name="text">The paragraph's text.</param>
    /// <param name="start">The line's first character.</param>
    /// <param name="end">One past the stretch's last character.</param>
    /// <param name="limit">The width the line may use.</param>
    /// <param name="widthTo">The width from <paramref name="start"/> to an index.</param>
    public static int Cut(string text, int start, int end, Length limit, Func<int, Length> widthTo)
    {
        int cut = start;
        TextElementEnumerator cells = StringInfo.GetTextElementEnumerator(text[start..end]);

        while (cells.MoveNext())
        {
            int next = start + cells.ElementIndex + cells.GetTextElement().Length;
            if (cut > start && widthTo(next) > limit) break;

            cut = next;
        }

        return cut;
    }
}
