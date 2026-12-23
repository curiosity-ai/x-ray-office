using System.Xml.Linq;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.OpenDocument.Styles;
using Shouldly;

namespace XRay.Office.OpenDocument.Tests;

/// <summary>
/// The path language of <c>svg:d</c>, the point list of <c>draw:points</c> and the transforms a
/// drawing states, in a space where one unit is one point.
/// </summary>
public class OdfSvgPathTests
{
    private static readonly AffineTransform Points =
        AffineTransform.Scale(Length.FromPoints(1).Emu, Length.FromPoints(1).Emu);

    private static string Written(GraphicsPath? path) => path is null ? "" : string.Join(' ', path.Commands.Select(
        command => command.Verb switch
        {
            PathVerb.MoveTo => $"M{At(command.Point)}",
            PathVerb.LineTo => $"L{At(command.Point)}",
            PathVerb.CubicTo => $"C{At(command.Control1)};{At(command.Control2)};{At(command.Point)}",
            _ => "Z",
        }));

    private static string At(DocPoint point) => FormattableString.Invariant(
        $"{Math.Round(point.X.Points, 2)},{Math.Round(point.Y.Points, 2)}");

    [Theory]
    // LibreOffice writes markers without separators and with several pairs to a command.
    [InlineData("M10 0l-10 30h20z", "M10,0 L0,30 L20,30 Z")]
    [InlineData("m5 5 10 0 0 10z", "M5,5 L15,5 L15,15 Z")]
    [InlineData("M0 0H10V20h-5v-5", "M0,0 L10,0 L10,20 L5,20 L5,15")]
    [InlineData("M0 0c0 10 10 10 10 0s10-10 10 0", "M0,0 C0,10;10,10;10,0 C10,-10;20,-10;20,0")]
    // A quadratic is raised to a cubic, and a new subpath starts from where the last one closed.
    [InlineData("M0 0Q15 30 30 0", "M0,0 C10,20;20,20;30,0")]
    [InlineData("M10 10h10v10zm5 5h1", "M10,10 L20,10 L20,20 Z M15,15 L16,15")]
    public void APathIsReadCommandForCommand(string data, string expected)
        => Written(OdfSvgPath.Parse(data, Points)).ShouldBe(expected);

    [Fact]
    public void AnArcEndsWhereItSaysAndBulgesTheWayItsFlagsSay()
    {
        GraphicsPath over = OdfSvgPath.Parse("M0 0A10 10 0 0 1 20 0", Points)!;
        GraphicsPath under = OdfSvgPath.Parse("M0 0A10 10 0 0 0 20 0", Points)!;

        over.Commands[^1].Point.X.Points.ShouldBe(20, 0.01);
        over.Bounds().Top.Points.ShouldBe(-10, 0.02);
        under.Bounds().Bottom.Points.ShouldBe(10, 0.02);
    }

    /// <summary>A damaged file must not take the drawing with it.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("M")]
    [InlineData("M0 0L")]
    [InlineData("M0 0C1 2 3")]
    [InlineData("M1e999 0L-1e999 1")]
    public void ADamagedPathIsReadAsFarAsItGoes(string? data)
        => Should.NotThrow(() => OdfSvgPath.Parse(data, Points));

    [Fact]
    public void APolygonClosesAndAPolylineDoesNot()
    {
        Written(OdfSvgPath.ParsePoints("0,0 10,0 10,10", Points, closed: true))
            .ShouldBe("M0,0 L10,0 L10,10 Z");
        Written(OdfSvgPath.ParsePoints("0,0 10,0 10,10", Points, closed: false))
            .ShouldBe("M0,0 L10,0 L10,10");
    }

    [Theory]
    [InlineData("matrix (2 0 0 3 1cm 2cm)", 2, 0, 0, 3)]
    [InlineData("skewY (0.7853981633974483)", 1, 1, 0, 1)]
    public void ATransformMayBeAMatrixOrASkewDownwards(string text, double a, double b, double c, double d)
    {
        AffineTransform read = OdfTransform.Parse(text)!.Value;

        read.A.ShouldBe(a, 1e-6);
        read.B.ShouldBe(b, 1e-6);
        read.C.ShouldBe(c, 1e-6);
        read.D.ShouldBe(d, 1e-6);
    }

    /// <summary>
    /// The innermost style that says anything of the colour decides, and its automatic flag beats
    /// its own colour.
    /// </summary>
    [Theory]
    [InlineData("auto", null, true)]
    [InlineData("red", null, false)]
    [InlineData("auto", "red", false)]
    [InlineData("red", "auto", true)]
    [InlineData("both", null, true)]
    [InlineData("plain", null, false)]
    public void TheAutomaticColourIsResolvedByLevel(string outer, string? inner, bool expected)
    {
        OdfStyles styles = new();
        styles.AddDocument(XElement.Parse("""
            <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                             xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0"
                             xmlns:fo="urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0">
              <office:styles>
                <style:style style:name="auto" style:family="text"><style:text-properties style:use-window-font-color="true"/></style:style>
                <style:style style:name="red" style:family="text"><style:text-properties fo:color="#ff0000"/></style:style>
                <style:style style:name="both" style:family="text"><style:text-properties fo:color="#ff0000" style:use-window-font-color="true"/></style:style>
                <style:style style:name="plain" style:family="text"/>
              </office:styles>
            </office:document>
            """));
        List<OdfStyleReference> cascade = [new(outer, OdfStyleFamily.Text)];
        if (inner is not null) cascade.Add(new(inner, OdfStyleFamily.Text));

        styles.HasAutomaticTextColour(cascade).ShouldBe(expected);
    }
}
