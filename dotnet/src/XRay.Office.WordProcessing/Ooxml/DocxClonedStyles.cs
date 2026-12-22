using System.Text;
using System.Xml.Linq;

namespace XRay.Office.WordProcessing.Ooxml;

/// <summary>
/// The paragraph styles LibreOffice replaces by a copy because a field calls them by another name.
/// </summary>
/// <remarks>
/// <para>
/// A <c>TOC … \t</c> and a <c>STYLEREF</c> name a style as the application showed it, <c>Heading 1</c> or a
/// translation, where <c>styles.xml</c> has <c>heading 1</c>. <c>DomainMapper_Impl::ConvertTOCStyleName</c>
/// finds the style by its id, which is that name without its spaces and accents, and when it is a built-in one
/// stored under a different name has <c>StyleSheetTable::CloneTOCStyle</c> copy it (tdf#153083). At the end of
/// the import <c>ApplyClonedTOCStyles</c> sets the copy on every body and table paragraph that had the
/// original.
/// </para>
/// <para>
/// Setting a style discards what the import had put on the paragraph itself, and that is where Writer keeps the
/// missing space above a paragraph after a break. So in such a style that space is there after all. The same
/// step drops the paragraph's own spacing, indents and alignment, which is a loss rather than a rule and is not
/// followed here.
/// </para>
/// </remarks>
internal static class DocxClonedStyles
{
    /// <summary>
    /// The built-in styles that have a Writer counterpart, numbered ones apart: the entries of
    /// <c>StyleSheetTable::ConvertStyleName</c>'s map that are not empty.
    /// </summary>
    private static readonly HashSet<string> BuiltIn = new(StringComparer.OrdinalIgnoreCase)
    {
        "Normal", "footnote text", "annotation text", "header", "footer", "index heading", "caption",
        "table of figures", "envelope address", "envelope return", "endnote text", "table of authorities",
        "List", "List Bullet", "List Bullet 2", "List Bullet 3", "List Bullet 4", "List Bullet 5",
        "List Number", "List Number 2", "List Number 3", "List Number 4", "List Number 5", "Title", "Closing",
        "Signature", "Body Text", "Body Text Indent", "List Continue", "List Continue 2", "List Continue 3",
        "List Continue 4", "List Continue 5", "Subtitle", "Salutation", "Body Text First Indent",
    };

    /// <summary>The ids of the styles the fields in some parts have copied.</summary>
    /// <param name="styles">The document's styles.</param>
    /// <param name="parts">The body, and the headers and footers, whose fields count as well.</param>
    public static HashSet<string> Of(WordStyles styles, IEnumerable<XElement> parts)
    {
        HashSet<string> cloned = new(StringComparer.Ordinal);

        foreach (XElement part in parts)
        {
            foreach (string instruction in Instructions(part))
            {
                foreach (string name in FieldInstructions.StylesNamed(instruction))
                {
                    if (styles.Find(IdOf(name), WordStyleType.Paragraph) is { Name: { } stored } style
                        && !string.Equals(stored, name, StringComparison.Ordinal)
                        && IsBuiltIn(stored))
                    {
                        cloned.Add(style.StyleId);
                    }
                }
            }
        }

        return cloned;
    }

    /// <summary>The id a style name shortens to: <c>msfilter::util::CreateDOCXStyleId</c>.</summary>
    private static string IdOf(string name)
        => string.Concat(name.Where(letter => char.IsAsciiLetterOrDigit(letter) || letter == '-'));

    private static bool IsBuiltIn(string name)
    {
        if (BuiltIn.Contains(name)) return true;

        int space = name.LastIndexOf(' ');
        return space > 0
            && name.Length == space + 2
            && name[^1] is >= '1' and <= '9'
            && name[..space].ToLowerInvariant() is "heading" or "toc" or "index";
    }

    /// <summary>Every field instruction in a part, put together from however many runs hold it.</summary>
    private static IEnumerable<string> Instructions(XElement part)
    {
        Stack<StringBuilder> open = new();

        foreach (XElement element in part.Descendants())
        {
            if (Word.Is(element, "fldSimple"))
            {
                if (Word.Attribute(element, "instr") is { } simple) yield return simple;
            }
            else if (Word.Is(element, "instrText"))
            {
                if (open.Count > 0) open.Peek().Append(element.Value);
            }
            else if (Word.Is(element, "fldChar"))
            {
                switch (Word.Attribute(element, "fldCharType"))
                {
                    case "begin":
                        open.Push(new StringBuilder());
                        break;

                    // The instruction ends here; what follows is the result, whose own fields push their own.
                    case "separate" when open.Count > 0:
                        yield return open.Peek().ToString();
                        open.Peek().Clear();
                        break;

                    case "end" when open.Count > 0:
                        if (open.Pop() is { Length: > 0 } unseparated) yield return unseparated.ToString();
                        break;
                }
            }
        }
    }
}
