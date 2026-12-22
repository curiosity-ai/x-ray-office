using System.Xml.Linq;
using XRay.Office.Core.Extraction;
using XRay.Office.Ooxml;

namespace XRay.Office.Presentations.Ooxml;

/// <summary>
/// Reads a slide's review comments and the deck's list of comment authors.
/// </summary>
/// <remarks>
/// <para>
/// A comment is a part of its own, reached by a <c>comments</c> relationship <em>from the
/// slide</em>; the authors are a second part reached by a <c>commentAuthors</c> relationship
/// from the presentation. Neither is named in the slide's XML, and neither can be found by
/// convention with any confidence — LibreOffice hard-codes <c>ppt/commentAuthors.xml</c>
/// (<c>oox/source/ppt/presentationfragmenthandler.cxx:666</c>) and that name is only a
/// convention, so the relationship is tried first and the conventional name kept as a fallback.
/// </para>
/// <para>
/// The text is a single <c>p:text</c> element, not a DrawingML text body: a comment has no runs
/// and no formatting, and a multi-paragraph comment arrives as one string with newlines in it.
/// That is what LibreOffice writes for a two-paragraph Impress annotation, and what it reads
/// back through <c>onCharacters</c> (<c>oox/source/ppt/slidefragmenthandler.cxx:219-228</c>).
/// </para>
/// <para>
/// Both vocabularies are read. PowerPoint 365 writes <em>threaded</em> comments into
/// <c>ppt/comments/modernComment_*.xml</c> under the <c>p188:</c> namespace, with their authors in
/// <c>ppt/authors.xml</c>, both behind Microsoft's own 2018 relationship types, and it writes no
/// legacy part beside them — so a deck saved that way loses every comment to a reader that knows
/// only <c>p:cmLst</c>. LibreOffice reads them from f5ab315c4de (27.2); 26.8 does not. A thread's
/// root comes first and its replies follow in the order the part states them, each a comment of
/// its own.
/// </para>
/// </remarks>
internal static class PptxComments
{
    /// <summary>The conventional author-list part name, used only when no relationship names one.</summary>
    private const string ConventionalAuthorsPart = "ppt/commentAuthors.xml";

    /// <summary>The namespace of the threaded comments and of their author list.</summary>
    private const string Modern = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";

    /// <summary>What the relationships to the threaded parts are typed as.</summary>
    private const string ModernRelationships = "http://schemas.microsoft.com/office/2018/10/relationships/";

    /// <summary>
    /// The comments on one slide, in the order the parts state them: the legacy part's first.
    /// </summary>
    /// <param name="file">The open deck.</param>
    /// <param name="slide">The slide whose comments are wanted.</param>
    public static IEnumerable<ContentSection> Read(PptxFile file, PptxSlide slide)
    {
        int index = 0;

        XElement? root = file.Load(file.TargetOfType(slide.PartName, "comments"));
        foreach (XElement comment in Ppt.Children(root, "cm"))
        {
            // A comment carries no runs, so its paragraphs are its newlines.
            string text = Ppt.Child(comment, "text")?.Value ?? string.Empty;
            yield return Section(file, comment, index++, text.Split('\n'));
        }

        XElement? threads = file.Load(file.TargetOfFullType(slide.PartName, ModernRelationships + "comments"));
        foreach (XElement thread in Elements(threads, "cm"))
        {
            yield return Section(file, thread, index++, ModernLines(thread));

            foreach (XElement reply in Elements(thread.Element(XName.Get("replyLst", Modern)), "reply"))
            {
                yield return Section(file, reply, index++, ModernLines(reply));
            }
        }
    }

    private static ContentSection Section(PptxFile file, XElement comment, int index, IEnumerable<string> lines)
    {
        ContentSection section = new()
        {
            Kind = SectionKind.Comment,
            Index = index,

            // The author is an id into the deck-wide list. An id naming nobody leaves the
            // name null rather than inventing one; LibreOffice substitutes "Anonymous"
            // (oox/source/ppt/comments.cxx:70), which would claim the file says something
            // it does not.
            Name = Ppt.Attribute(comment, "authorId") is { } id
                   && file.CommentAuthors.TryGetValue(id, out string? author)
                ? author
                : null,
        };

        // An empty comment is still a comment somebody left, and its author is worth reporting.
        foreach (string line in lines)
        {
            ContentParagraph paragraph = new();
            string trimmed = line.TrimEnd('\r');
            if (trimmed.Length > 0) paragraph.Children.Add(new ContentRun { Text = trimmed });
            section.Children.Add(paragraph);
        }

        return section;
    }

    /// <summary>
    /// The paragraphs of a threaded comment's own body.
    /// </summary>
    /// <remarks>
    /// This one <em>is</em> a DrawingML text body. Only the element's own <c>p188:txBody</c> is
    /// taken: a thread's replies sit inside the thread's element, before its body.
    /// </remarks>
    private static IEnumerable<string> ModernLines(XElement comment)
        => comment.Element(XName.Get("txBody", Modern))
               ?.Elements(XName.Get("p", OoxmlNamespaces.DrawingML))
               .Select(paragraph => string.Concat(
                   paragraph.Descendants(XName.Get("t", OoxmlNamespaces.DrawingML)).Select(text => text.Value)))
           ?? [];

    private static IEnumerable<XElement> Elements(XElement? parent, string localName)
        => parent?.Elements(XName.Get(localName, Modern)) ?? [];

    /// <summary>
    /// The deck's comment authors, by the id a comment refers to them with.
    /// </summary>
    /// <param name="file">The open deck.</param>
    public static Dictionary<string, string> ReadAuthors(PptxFile file)
    {
        Dictionary<string, string> authors = new(StringComparer.Ordinal);

        XElement? root = file.Load(file.TargetOfType(file.MainPartName, "commentAuthors"))
                         ?? file.Load(ConventionalAuthorsPart);
        foreach (XElement author in Ppt.Children(root, "cmAuthor"))
        {
            if (Ppt.Attribute(author, "id") is not { } id) continue;
            authors[id] = Ppt.Attribute(author, "name") ?? string.Empty;
        }

        // The threaded list's ids are braced GUIDs and the legacy list's are small integers, so
        // the two share one dictionary without meeting.
        XElement? modern = file.Load(file.TargetOfFullType(file.MainPartName, ModernRelationships + "authors"));
        foreach (XElement author in Elements(modern, "author"))
        {
            if (Ppt.Attribute(author, "id") is not { } id) continue;
            authors[id] = Ppt.Attribute(author, "name") ?? string.Empty;
        }

        return authors;
    }
}
