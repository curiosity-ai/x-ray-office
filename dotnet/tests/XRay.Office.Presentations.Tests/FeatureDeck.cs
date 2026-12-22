using XRay.Office.Core;
using XRay.Office.Core.Documents;
using XRay.Office.Presentations.Layout;
using XRay.Office.TestKit;

namespace XRay.Office.Presentations.Tests;

/// <summary>A slide of a committed deck, laid out.</summary>
internal static class FeatureDeck
{
    public static LaidOutSlide Slide(string name, int index)
        => Slide(DocumentSource.FromFile(Corpus.Require(name)), index);

    public static LaidOutSlide Slide(DocumentSource source, int index)
    {
        using IDocument document = new PresentationReader().Read(source);

        return ((SlidePages)((IPaginatedDocument)document).Layout()).Slides[index];
    }
}
