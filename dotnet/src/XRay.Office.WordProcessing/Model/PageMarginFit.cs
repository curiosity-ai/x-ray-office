using XRay.Office.Core.Units;

namespace XRay.Office.WordProcessing.Model;

/// <summary>
/// Shrinks a DOCX or RTF section's top and bottom margins when together they leave the page no body.
/// </summary>
/// <remarks>
/// With margins as tall as the page every line lies off it and the text is lost. Both importers share
/// <c>SectionPropertyMap::PrepareHeaderFooterProperties</c>, which from 27.2 (965bf358cc3) shrinks the two in
/// proportion until 1 mm of body is left; 26.8 draws nothing. Only margins that leave nothing at all are
/// touched here: a sliver of a body is one 26.8 does draw in, at the stated margin.
/// </remarks>
internal static class PageMarginFit
{
    /// <summary><c>MIN_BODY_HEIGHT</c>, in hundredths of a millimetre.</summary>
    private const long MinimumBody = 100;

    /// <summary>The margins to lay the page out with.</summary>
    public static (Length Top, Length Bottom) Apply(Length pageHeight, Length top, Length bottom)
    {
        long above = Math.Max(0, top.Mm100);
        long below = Math.Max(0, bottom.Mm100);
        long height = pageHeight.Mm100;

        if (height <= 0 || above + below < height) return (top, bottom);

        long most = Math.Max(0, height - MinimumBody);
        long shrunk = above * most / (above + below);

        return (Length.FromMm100(shrunk), Length.FromMm100(most - shrunk));
    }
}
