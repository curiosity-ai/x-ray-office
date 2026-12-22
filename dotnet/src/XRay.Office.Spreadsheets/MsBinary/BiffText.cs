namespace XRay.Office.Spreadsheets.MsBinary;

/// <summary>What BIFF8 and BIFF12 strings have in common once their characters are read.</summary>
internal static class BiffText
{
    /// <summary>
    /// The characters read, with every surrogate that has no partner written as a question mark.
    /// </summary>
    /// <remarks>
    /// <c>XclImpStream::ReadUniString</c> (<c>sc/source/filter/excel/xistream.cxx</c>:895-910) and
    /// <c>BiffHelper::readString</c> (<c>sc/source/filter/oox/biffhelper.cxx</c>:95-104) both send
    /// such a string through UTF-8 and back. One character stays one character, so the formatting
    /// runs that follow a string still line up with it.
    /// </remarks>
    public static string PairedSurrogates(string characters)
    {
        int at = characters.AsSpan().IndexOfAnyInRange('\uD800', '\uDFFF');
        if (at < 0) return characters;

        char[] kept = characters.ToCharArray();
        for (; at < kept.Length; at++)
        {
            if (!char.IsSurrogate(kept[at])) continue;

            if (at + 1 < kept.Length && char.IsSurrogatePair(kept[at], kept[at + 1])) at++;
            else kept[at] = '?';
        }

        return new string(kept);
    }
}
