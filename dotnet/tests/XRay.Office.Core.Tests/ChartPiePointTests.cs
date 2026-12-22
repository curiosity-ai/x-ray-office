using XRay.Office.Core.Charts;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using Shouldly;

namespace XRay.Office.Core.Tests;

/// <summary>What one slice or point states for itself.</summary>
public class ChartPiePointTests
{
    /// <summary>Half an em per character, 1.15 em a line.</summary>
    private sealed class Ruler : IChartTextMeasurer
    {
        public DocSize Measure(string text, Length size, string? family, bool bold)
            => new(size * (0.5 * text.Length) * (bold ? 1.1 : 1.0), size * 1.15);
    }

    private static readonly DocRect Frame =
        new(Length.Zero, Length.Zero, Length.FromPoints(400), Length.FromPoints(300));

    private static readonly Colour Red = Colour.FromRgb(0xCC0000);
    private static readonly Colour Green = Colour.FromRgb(0x00CC00);
    private static readonly Colour Blue = Colour.FromRgb(0x0000CC);

    private static ChartDrawing Place(ChartPlot plot) => ChartLayout.Place(plot, Frame, new Ruler());

    private static DocRect Bounds(ChartShape shape)
    {
        List<DocPoint> points =
            [.. shape.Path.Commands.Where(command => command.Verb != PathVerb.Close)
                        .Select(command => command.Point)];

        Length left = points.Min(point => point.X);
        Length top = points.Min(point => point.Y);

        return new DocRect(
            left, top, points.Max(point => point.X) - left, points.Max(point => point.Y) - top);
    }

    private static ChartPlot Pie(params ChartPointStyle?[] points) => new()
    {
        Kind = ChartPlotKind.Pie,
        Categories = ["a", "b"],
        Series =
        [
            new ChartSeries("s", [50.0, 50.0], PointFills: [Red, Green]) { PointStyles = points },
        ],
    };

    private static DocRect Slice(ChartDrawing drawing, Colour colour)
        => Bounds(drawing.Shapes.First(shape => shape.Fill == colour));

    /// <summary>
    /// The largest explosion shrinks the pie, and only the slices that state one move out.
    /// </summary>
    [Fact]
    public void AnExplodedSliceStandsApartFromTheOther()
    {
        ChartDrawing whole = Place(Pie());
        ChartDrawing apart = Place(Pie(new ChartPointStyle(Explosion: 0.5)));

        Slice(whole, Red).Left.Points.ShouldBe(Slice(whole, Green).Right.Points, 0.5);
        (Slice(apart, Red).Left - Slice(apart, Green).Right).Points
            .ShouldBe(Slice(apart, Green).Height.Points / 4, 1.0);
        Slice(apart, Green).Height.ShouldBeLessThan(Slice(whole, Green).Height);
    }

    [Fact]
    public void TheFirstSliceStartsAtTheAngleTheChartStates()
    {
        ChartDrawing plain = Place(Pie());
        ChartDrawing turned = Place(Pie() with { FirstSliceAngle = 90.0 });

        // From twelve o'clock the first half is the right one; from three it is the lower one.
        Slice(plain, Red).Height.ShouldBeGreaterThan(Slice(plain, Red).Width);
        Slice(turned, Red).Width.ShouldBeGreaterThan(Slice(turned, Red).Height);
        Slice(turned, Red).Top.ShouldBeGreaterThan(Slice(turned, Green).Top);
    }

    /// <summary>A slice with no fill and no line is a gap, which is how a gauge is drawn.</summary>
    [Fact]
    public void ASliceWithNeitherFillNorLineIsNotDrawn()
    {
        ChartDrawing drawing = Place(Pie(null, new ChartPointStyle(StatesFill: true, StatesLine: true)));

        drawing.Shapes.ShouldNotContain(shape => shape.Fill == Green);
        drawing.Shapes.ShouldContain(shape => shape.Fill == Red);
    }

    [Fact]
    public void ASliceIsOutlinedInItsOwnLine()
    {
        ChartDrawing drawing = Place(Pie(
            null, new ChartPointStyle(StatesLine: true, Line: Blue, LineWidth: Length.FromPoints(3))));

        ChartShape slice = drawing.Shapes.First(shape => shape.Fill == Green);
        slice.Line.ShouldBe(Blue);
        slice.LineWidth.ShouldBe(Length.FromPoints(3));
        drawing.Shapes.First(shape => shape.Fill == Red).Line.ShouldNotBe(Blue);
    }

    [Fact]
    public void AColumnIsOutlinedInItsOwnLine()
    {
        ChartDrawing drawing = Place(new ChartPlot
        {
            Categories = ["a", "b"],
            Series =
            [
                new ChartSeries("s", [1.0, 2.0], Red)
                {
                    PointStyles =
                        [null, new ChartPointStyle(StatesLine: true, Line: Blue, LineWidth: Length.FromPoints(2))],
                },
            ],
        });

        drawing.Shapes.Where(shape => shape.Fill == Red).Select(shape => shape.Line)
            .ShouldBe([null, Blue]);
    }

    /// <summary>A timeline marks its first point and hides the others' symbols.</summary>
    [Fact]
    public void APointsOwnMarkerReplacesTheSeries()
    {
        ChartDrawing drawing = Place(new ChartPlot
        {
            Kind = ChartPlotKind.Line,
            Categories = ["a", "b"],
            Series =
            [
                new ChartSeries("s", [1.0, 2.0], Line: Red)
                {
                    Marker = ChartMarker.None,
                    PointStyles =
                    [
                        new ChartPointStyle
                        {
                            Marker = new ChartPointMarker(ChartMarker.Circle, Length.FromPoints(12), Green),
                        },
                    ],
                },
            ],
        });

        ChartShape marker = drawing.Shapes.Single(shape => shape.Fill == Green);
        Bounds(marker).Width.Points.ShouldBe(12.0, 0.5);
    }

    /// <summary>The best score of a radar chart touches the outer ring.</summary>
    [Fact]
    public void ARadarChartsLargestValueReachesTheOuterRing()
    {
        ChartDrawing drawing = Place(new ChartPlot
        {
            Kind = ChartPlotKind.Radar,
            Categories = ["a", "b", "c"],
            ValueScale = new ChartScaleRequest(MajorUnit: 1.0),
            Series = [new ChartSeries("s", [5.0, 1.0, 1.0], Line: Red)],
        });

        drawing.Labels.Select(label => label.Text).ShouldContain("5");
        drawing.Labels.Select(label => label.Text).ShouldNotContain("6");
    }

    /// <summary>A reversed category axis runs a radar chart the other way round.</summary>
    [Fact]
    public void AReversedRadarRunsTheOtherWay()
    {
        ChartPlot plot = new()
        {
            Kind = ChartPlotKind.Radar,
            Categories = ["top", "two", "three", "four"],
            Series = [new ChartSeries("s", [1.0, 2.0, 3.0, 4.0], Line: Red)],
        };

        static Length X(ChartDrawing drawing, string text)
            => drawing.Labels.Single(label => label.Text == text).At.X;

        ChartDrawing plain = Place(plot);
        ChartDrawing turned = Place(plot with { CategoriesReversed = true });

        X(plain, "two").ShouldBeGreaterThan(X(plain, "four"));
        X(turned, "two").ShouldBeLessThan(X(turned, "four"));
        X(turned, "top").Points.ShouldBe(
            (turned.PlotArea.Left + (turned.PlotArea.Width / 2)).Points, 1.0);
    }
}
