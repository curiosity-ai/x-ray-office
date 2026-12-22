using XRay.Office.Core.Documents;
using XRay.Office.Core.Graphics;
using XRay.Office.Presentations.Layout;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// How the contours of a custom geometry combine: within one <c>a:path</c> by the even-odd rule,
/// between two of them not at all.
/// </summary>
/// <remarks>
/// <c>slide-even-odd-path.pptx</c> is hand-written, and 26.8.4.1 and 27.2 beta 1 agree on all of it:
/// two contours of one path leave a hole where they overlap whichever way they run, and a second
/// path is painted over the first. Filling by the non-zero rule turned every icon whose contours
/// run the same way into a solid blob.
/// </remarks>
public class SlideEvenOddFillTests
{
    [Theory]
    [InlineData("One path", FillRule.EvenOdd, 0)]
    [InlineData("Two paths", FillRule.NonZero, 0)]
    [InlineData("Hole and cover", FillRule.EvenOdd, 1)]
    public void EachPathIsFilledOnItsOwn(string name, FillRule rule, int further)
    {
        using IDocument read = new PresentationReader().Read(
            DocumentSource.FromFile(Corpus.Require("slide-even-odd-path.pptx")));
        PlacedShape shape = ((SlidePages)((IPaginatedDocument)read).Layout()).Slides[0].Shapes
            .Single(placed => placed.Name == name);

        shape.FillRule.ShouldBe(rule);
        shape.ShadedParts.Count.ShouldBe(further);
        shape.ShadedParts.ShouldAllBe(part => part.Brightness == 0);
    }
}
