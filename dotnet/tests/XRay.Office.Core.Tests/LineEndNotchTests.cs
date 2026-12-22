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
}
