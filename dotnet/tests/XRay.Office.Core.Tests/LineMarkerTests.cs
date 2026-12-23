using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using Shouldly;

namespace XRay.Office.Core.Tests;

/// <summary>An arrowhead stated as an outline, and the bounds of a path it is scaled by.</summary>
public class LineMarkerTests
{
    private static DocPoint At(double x, double y) => new(Length.FromPoints(x), Length.FromPoints(y));

    private static readonly GraphicsPath Triangle =
        new GraphicsPath().MoveTo(At(10, 0)).LineTo(At(0, 30)).LineTo(At(20, 30)).Close();

    private static readonly GraphicsPath Line = new GraphicsPath().MoveTo(At(0, 0)).LineTo(At(100, 0));

    /// <summary>
    /// The marker's width is stated and its length follows; the line stops short of its base by a
    /// fifteenth of the width, so that no gap shows (<c>b2dlinegeometry.cxx</c>).
    /// </summary>
    [Fact]
    public void AMarkerPointsAtTheEndAndTheLineStopsInsideIt()
    {
        (GraphicsPath shaft, List<GraphicsPath> markers) = LineEnds.ApplyMarkers(
            Line, null, new LineMarker(Triangle, Length.FromPoints(10), IsCentred: false));

        DocRect head = markers.ShouldHaveSingleItem().Bounds();
        head.Right.Points.ShouldBe(100, 0.01);
        head.Left.Points.ShouldBe(85, 0.01);
        head.Top.Points.ShouldBe(-5, 0.01);
        head.Bottom.Points.ShouldBe(5, 0.01);
        shaft.Bounds().Right.Points.ShouldBe(85 + (10 / 15.0), 0.01);
    }

    [Fact]
    public void ACentredMarkerStandsOnTheEnd()
    {
        DocRect head = LineEnds.ApplyMarkers(
                Line, new LineMarker(Triangle, Length.FromPoints(10), IsCentred: true), null)
            .Markers.ShouldHaveSingleItem().Bounds();

        head.Left.Points.ShouldBe(-7.5, 0.01);
        head.Right.Points.ShouldBe(7.5, 0.01);
    }

    [Fact]
    public void TheBoundsOfACurveAreWhereItRuns()
    {
        DocRect bounds = new GraphicsPath()
            .MoveTo(At(0, 0)).CubicTo(At(0, 40), At(40, 40), At(40, 0)).Bounds();

        bounds.Bottom.Points.ShouldBe(30, 0.01);
        bounds.Right.Points.ShouldBe(40, 0.01);
        new GraphicsPath().Bounds().ShouldBe(DocRect.Empty);
    }
}
