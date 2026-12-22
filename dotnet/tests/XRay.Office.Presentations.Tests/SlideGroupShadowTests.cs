using XRay.Office.Core.Documents;
using XRay.Office.Core.Graphics;
using XRay.Office.Presentations.Layout;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// The shadow of a <c>p:grpSp</c>, which its shapes cast because a group draws nothing itself.
/// </summary>
/// <remarks>
/// LibreOffice 0bbac8713c4 (tdf#153011), in 27.2. <c>slide-group-shadow.pptx</c> is hand-written and
/// has one shape per rule of it; 27.2 beta 1 draws a shadow for exactly the shapes named here, and
/// 26.8.4.1 for none but the one that states its own.
/// </remarks>
public class SlideGroupShadowTests
{
    [Theory]
    [InlineData("Card", true)]
    [InlineData("On the card", false)]
    [InlineData("Half on the card", true)]
    [InlineData("Translucent", true)]
    [InlineData("On the translucent", true)]
    [InlineData("In a nested group", true)]
    [InlineData("In a nested group on the card", false)]
    [InlineData("In a scaled group", false)]
    [InlineData("In no group", false)]
    public void AShapeCastsItsGroupsShadowUnlessTheGroupAlreadyCoversIt(string name, bool casts)
    {
        SlideShadow? shadow = Shape(name).Shadow;

        shadow.HasValue.ShouldBe(casts);
        if (shadow is not { } cast) return;

        cast.Colour.ShouldBe(Colour.Black);
        cast.Opacity.ShouldBe(0.4, 0.01);
        cast.OffsetX.Points.ShouldBe(4.243, 0.05);
        cast.OffsetY.Points.ShouldBe(4.243, 0.05);
    }

    [Fact]
    public void AShapesOwnShadowWins()
        => Shape("Own shadow").Shadow.ShouldNotBeNull().Colour.ShouldBe(Colour.FromRgb(0xFF0000));

    private static PlacedShape Shape(string name)
    {
        using IDocument read = new PresentationReader().Read(
            DocumentSource.FromFile(Corpus.Require("slide-group-shadow.pptx")));

        return ((SlidePages)((IPaginatedDocument)read).Layout()).Slides[0].Shapes
            .Single(shape => shape.Name == name);
    }
}
