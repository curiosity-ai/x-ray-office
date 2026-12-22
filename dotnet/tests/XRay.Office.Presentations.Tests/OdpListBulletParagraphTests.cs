using XRay.Office.Core;
using XRay.Office.Core.Documents;
using XRay.Office.Presentations.Layout;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// Which paragraphs of an ODF list draw the level's bullet.
/// </summary>
/// <remarks>
/// The first of each <c>text:list-item</c>, with text or without, and no other. The fixture's header
/// describes each slide; the counts are 26.8.4.1's.
/// </remarks>
public class OdpListBulletParagraphTests
{
    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 2)]
    [InlineData(3, 2)]
    [InlineData(4, 2)]
    [InlineData(5, 2)]
    [InlineData(6, 2)]
    [InlineData(7, 3)]
    [InlineData(8, 3)]
    [InlineData(9, 0)]
    [InlineData(10, 3)]
    [InlineData(11, 3)]
    [InlineData(12, 3)]
    public void OnlyAnItemsFirstParagraphIsBulleted(int slide, int bullets)
    {
        using IDocument document = new PresentationReader().Read(
            DocumentSource.FromFile(Corpus.Require("odp-list-bullet-paragraphs.fodp")));

        SlidePages pages = (SlidePages)((IPaginatedDocument)document).Layout();

        pages.Slides[slide - 1].Shapes
            .Where(shape => shape.Text is not null)
            .SelectMany(shape => shape.Text!.Runs)
            .Count(run => run.Run.Text is "\u2022" or "\u25CF")
            .ShouldBe(bullets);
    }
}
