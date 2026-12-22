using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Presentations.Layout;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// A binary group's own turn and mirror carry its members, and their words stay readable.
/// </summary>
/// <remarks>
/// The expected places are the arithmetic of the group's box, 200 to 500 across and 150 to 270 down
/// with a triangle at its left edge and a rectangle at its right one, and LibreOffice 26.8.4.1 draws
/// every slide so.
/// </remarks>
public class PptTurnedGroupTests
{
    private const double Tolerance = 0.3;

    private static (List<DocPoint> Triangle, List<DocPoint> Box, PlacedText Text) Group(int slide)
    {
        List<PlacedShape> shapes = [.. FeatureDeck.Slide("ppt-turned-groups.ppt", slide).Shapes];
        shapes.Count.ShouldBe(2);

        return (Points(shapes[0]), Points(shapes[1]), shapes[1].Text.ShouldNotBeNull());

        static List<DocPoint> Points(PlacedShape shape) => [.. shape.Outline.Commands
            .Where(command => command.Verb != PathVerb.Close).Select(command => command.Point)];
    }

    private static void ShouldHold(List<DocPoint> points, double x, double y)
        => points.ShouldContain(
            point => Math.Abs(point.X.Points - x) < Tolerance && Math.Abs(point.Y.Points - y) < Tolerance,
            $"({x}, {y}) in {string.Join(' ', points.Select(p => $"({p.X.Points:F1},{p.Y.Points:F1})"))}");

    /// <summary>
    /// The triangle's apex and its right-angled corner, which tell every turn and mirror apart, and
    /// the rectangle's top left corner as it was before.
    /// </summary>
    [Theory]
    [InlineData(0, 200, 150, 200, 270, 350, 170)]
    [InlineData(1, 500, 150, 500, 270, 350, 170)]
    [InlineData(2, 200, 270, 200, 150, 350, 250)]
    public void AMirroredGroupMirrorsWhatIsInIt(
        int slide, double apexX, double apexY, double cornerX, double cornerY, double boxX, double boxY)
    {
        (List<DocPoint> triangle, List<DocPoint> box, _) = Group(slide);

        ShouldHold(triangle, apexX, apexY);
        ShouldHold(triangle, cornerX, cornerY);
        ShouldHold(box, boxX, boxY);
    }

    [Fact]
    public void ATurnedGroupTurnsWhatIsInIt()
    {
        (List<DocPoint> triangle, List<DocPoint> box, _) = Group(3);

        foreach ((List<DocPoint> points, double x, double y) in new[]
                 { (triangle, 200.0, 150.0), (triangle, 200.0, 270.0), (triangle, 260.0, 270.0), (box, 500.0, 230.0) })
        {
            // About the group's middle, clockwise.
            (double sin, double cos) = Math.SinCos(Math.PI / 6);
            (double dx, double dy) = (x - 350, y - 210);
            ShouldHold(points, 350 + (dx * cos) - (dy * sin), 210 + (dx * sin) + (dy * cos));
        }
    }

    /// <summary>
    /// At a quarter turn the box the group states is the one it fills afterwards, so its members are
    /// laid out in one 120 wide and 300 high.
    /// </summary>
    [Theory]
    [InlineData(4, 500, 200)]
    [InlineData(5, 200, 500)]
    public void AQuarterTurnedGroupStatesTheBoxItEndsUpIn(int slide, double apexX, double cornerX)
    {
        (List<DocPoint> triangle, _, _) = Group(slide);

        ShouldHold(triangle, apexX, 150);
        ShouldHold(triangle, cornerX, 150);
        ShouldHold(triangle, cornerX, 174);
    }

    /// <summary>
    /// Mirrored left to right the words stay as they were; top to bottom they turn by half a turn.
    /// </summary>
    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(1, 1, 0)]
    [InlineData(2, -1, 0)]
    [InlineData(3, 0.866, 0.5)]
    [InlineData(4, 0, 1)]
    [InlineData(5, 0, -1)]
    public void ItsWordsAreNeverMirrored(int slide, double alongX, double alongY)
    {
        PlacedText text = Group(slide).Text;
        AffineTransform matrix = text.Transform;

        // Neither mirrored nor stretched, and reading the way the turn takes them.
        ((matrix.A * matrix.D) - (matrix.B * matrix.C)).ShouldBe(1, 0.001);
        matrix.A.ShouldBe(alongX, 0.001);
        matrix.B.ShouldBe(alongY, 0.001);
        text.Runs[0].Run.FontSize.Points.ShouldBe(20, 0.05);
    }
}
