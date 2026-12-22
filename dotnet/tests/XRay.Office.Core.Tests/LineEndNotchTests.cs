using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using Shouldly;

namespace XRay.Office.Core.Tests;

/// <summary>
/// A shaft is shortened by its marker's whole length, notched back or not.
/// </summary>
/// <remarks>
/// Releases 26.8.1 to 26.8.3 stopped a notched marker's shaft at the notch (upstream
/// <c>a0c13790095</c>); 26.8.4 reverted it (<c>573985f6972</c>, tdf#174517). Measured on
/// <c>slide-shape-features.pptx</c> slide 3, a large stealth tail on a 3 pt line ending at 504 pt:
/// 26.8.4.1's shaft ends at <b>489.969</b>, as 26.2.4.2's did, where 26.8.3.1's ended at 495.978.
/// </remarks>
public sealed class LineEndNotchTests
{
    private static readonly Stroke Pen = new(Paint.Solid(Colour.FromRgb(0x000000)), Length.FromPoints(3));

    private static double ShaftEnd(string type)
    {
        GraphicsPath line = new GraphicsPath()
            .MoveTo(new DocPoint(Length.FromPoints(100), Length.Zero))
            .LineTo(new DocPoint(Length.FromPoints(504), Length.Zero));

        (GraphicsPath shaft, _) = LineEnds.Apply(line, Pen, default, new LineEnd(type, "lg", "lg"));
        return shaft.Commands[^1].Point.X.Points;
    }

    /// <summary>The stealth marker's notch, at 60 % of its length, does not decide the shaft.</summary>
    [Fact]
    public void AStealthShaftIsShortenedByTheWholeMarker() => ShaftEnd("stealth").ShouldBe(490.0, 0.01);

    /// <summary>The triangle, which has no notch.</summary>
    [Fact]
    public void ATriangleShaftIsShortenedByTheWholeMarker() => ShaftEnd("triangle").ShouldBe(490.0, 0.01);

    /// <summary>The open arrow's marker is five and a half pen widths long.</summary>
    [Fact]
    public void AnOpenArrowShaftRunsToItsBack()
        => ShaftEnd("arrow").ShouldBe(504 - (5.5 * 3) + (5.5 * 3 / 15), 0.01);

    /// <summary>
    /// A curve's marker lies along the chord to where its back meets the curve, and the curve is
    /// cut there rather than left running through it.
    /// </summary>
    [Fact]
    public void AMarkerOnACurveFollowsTheCurve()
    {
        // A quarter of a circle of 100 points: right from the top, down at the end.
        const double Handle = 100 * 0.5522847498;
        GraphicsPath curve = new GraphicsPath()
            .MoveTo(At(0, 0))
            .CubicTo(At(Handle, 0), At(100, 100 - Handle), At(100, 100));

        (GraphicsPath shaft, IReadOnlyList<GraphicsPath> markers) =
            LineEnds.Apply(curve, Pen, default, new LineEnd("triangle", "med", "med"));

        // Nine points along the arc less the overlap of a fifteenth, in radians of the circle.
        shaft.Commands.Count.ShouldBe(2);
        shaft.Commands[1].Verb.ShouldBe(PathVerb.CubicTo);
        double left = 9 * 14 / 15.0 / 100;
        shaft.Commands[1].Point.X.Points.ShouldBe(100 * Math.Cos(left), 0.05);
        shaft.Commands[1].Point.Y.Points.ShouldBe(100 - (100 * Math.Sin(left)), 0.05);

        // The tip at the end, and the back across the chord: leaning, where the tangent is upright.
        PathCommand[] marker = [.. markers.ShouldHaveSingleItem().Commands.Where(c => c.Verb != PathVerb.Close)];
        marker.ShouldContain(c => Math.Abs(c.Point.X.Points - 100) < 0.01 && Math.Abs(c.Point.Y.Points - 100) < 0.01);
        double back = marker.Average(c => c.Point.X.Points);
        back.ShouldBeInRange(99.5, 99.95);
    }

    /// <summary>A line bent at right angles keeps its corners and loses only its ends.</summary>
    [Fact]
    public void ABentLineIsShortenedAlongItself()
    {
        // The last leg is shorter than the marker, so the cut is on the one before it.
        GraphicsPath bent = new GraphicsPath().MoveTo(At(0, 0)).LineTo(At(100, 0)).LineTo(At(100, 5));

        (GraphicsPath shaft, _) = LineEnds.Apply(bent, Pen, default, new LineEnd("triangle", "med", "med"));

        shaft.Commands.Count.ShouldBe(2);
        shaft.Commands[1].Point.X.Points.ShouldBe(105 - (9 * 14 / 15.0), 0.01);
        shaft.Commands[1].Point.Y.Points.ShouldBe(0, 0.01);
    }

    private static DocPoint At(double x, double y) => new(Length.FromPoints(x), Length.FromPoints(y));
}
