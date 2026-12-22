using XRay.Office.Core.Charts;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using Shouldly;

namespace XRay.Office.Core.Tests;

/// <summary>Charts that hold more than one type group, or more than one value axis.</summary>
public class ChartCombinationLayoutTests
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

    private static DocRect Filled(ChartDrawing drawing, Colour colour)
        => Bounds(drawing.Shapes.Single(shape => shape.Fill == colour));

    private static bool HasLabel(ChartDrawing drawing, string text)
        => drawing.Labels.Any(label => label.Text == text);

    /// <summary>
    /// A line over stacked columns is not on top of the stack, so it does not double the axis.
    /// </summary>
    /// <remarks>Waterfalls and the clustered stacks of <c>004_Contextures</c> are built so.</remarks>
    [Fact]
    public void ALineOverStackedColumnsIsNotAddedToTheirSum()
    {
        ChartSeriesGroup stacked = new(IsStacked: true);
        ChartSeriesGroup plain = new();

        ChartDrawing drawing = Place(new ChartPlot
        {
            IsStacked = true,
            Categories = ["a", "b"],
            Series =
            [
                new ChartSeries("low", [70.0, 60.0], Red) { Group = stacked },
                new ChartSeries("high", [40.0, 30.0], Green) { Group = stacked },
                new ChartSeries("top", [110.0, 90.0], Line: Blue, Kind: ChartPlotKind.Line)
                    { Group = plain },
            ],
        });

        HasLabel(drawing, "120").ShouldBeTrue();
        HasLabel(drawing, "250").ShouldBeFalse();
        HasLabel(drawing, "200").ShouldBeFalse();
    }

    /// <summary>A deleted secondary axis is no scale: its columns are measured on the other one.</summary>
    [Fact]
    public void ASeriesOnADeletedSecondaryAxisIsMeasuredAgainstThePrimaryOne()
    {
        ChartPlot plot = new()
        {
            Categories = ["a"],
            ValueScale = new ChartScaleRequest(0.0, 100.0),
            SecondaryValueScale = new ChartScaleRequest(0.0, 10.0),
            Series =
            [
                new ChartSeries("one", [100.0], Red),
                new ChartSeries("two", [10.0], Green) { AxisIndex = 1 },
            ],
        };

        DocRect own = Filled(Place(plot), Green);
        DocRect shared = Filled(Place(plot with { SecondarySharesPrimary = true }), Green);

        (shared.Height.Emu / (double)own.Height.Emu).ShouldBe(0.1, 0.01);
    }

    /// <summary>The category axis stands where the value axis says, and its line with it.</summary>
    [Fact]
    public void AScatterChartsAxisStandsAtTheZeroOfItsValues()
    {
        ChartDrawing drawing = Place(new ChartPlot
        {
            Kind = ChartPlotKind.Scatter,
            ValueScale = new ChartScaleRequest(-10.0, 10.0, 5.0),
            Series =
            [
                new ChartSeries("s", [-8.0, 8.0], Line: Red)
                    { XValues = [1.0, 2.0], Marker = ChartMarker.Circle },
            ],
        });

        Length middle = drawing.PlotArea.Top + (drawing.PlotArea.Height / 2);

        drawing.Lines.ShouldContain(line =>
            line.From.Y == line.To.Y
            && (line.To.X - line.From.X) >= drawing.PlotArea.Width - Length.FromPoints(1)
            && Math.Abs((line.From.Y - middle).Points) < 0.5);
    }

    /// <summary>A date the axis does not reach does not stretch the values either.</summary>
    [Fact]
    public void AValueBeforeTheFirstDateOfTheAxisDoesNotWidenTheValueAxis()
    {
        double?[] dates = [40000.0, 41000.0, 41001.0];

        ChartPlot plot = new()
        {
            Kind = ChartPlotKind.Line,
            Categories = ["x", "y", "z"],
            DateAxis = ChartDateScale.Resolve(dates, statedMinimum: 41000.0, statedMaximum: 41001.0),
            Series = [new ChartSeries("s", [90.0, 4.0, 5.0], Line: Red)],
        };

        HasLabel(Place(plot), "100").ShouldBeFalse();
        HasLabel(Place(plot with { DateAxis = ChartDateScale.Resolve(dates) }), "100").ShouldBeTrue();
    }

    /// <summary>Areas in file order leave the last series in front.</summary>
    [Fact]
    public void AreasStatedInFileOrderLeaveTheLastSeriesInFront()
    {
        ChartPlot plot = new()
        {
            Kind = ChartPlotKind.Area,
            Categories = ["a", "b"],
            Series =
            [
                new ChartSeries("all", [10.0, 12.0], Red),
                new ChartSeries("part", [3.0, 4.0], Green),
            ],
        };

        Colour?[] Order(ChartPlot one) =>
            [.. Place(one).Shapes.Select(shape => shape.Fill).Where(fill => fill == Red || fill == Green)];

        Order(plot with { AreasInFileOrder = true })[^1].ShouldBe(Green);
        Order(plot)[^1].ShouldBe(Red);
    }

    /// <summary>The innermost row of a complex category axis has a slot for every category.</summary>
    [Fact]
    public void AnInnerCategoryBesideABlankOneStaysUnderItsOwnSlot()
    {
        ChartDrawing drawing = Place(new ChartPlot
        {
            Categories = ["", "W", "L", ""],
            CategoryLevels = [[null, "W", "L", null], ["Week", null, null, null]],
            Series = [new ChartSeries("s", [null, 4.0, 5.0, null], Red)],
        });

        double at = (double)(drawing.Labels.Single(label => label.Text == "L").At.X
                             - drawing.PlotArea.Left).Emu / drawing.PlotArea.Width.Emu;

        at.ShouldBe(2.5 / 4, 0.01);
    }

    /// <summary>
    /// The labels of a waterfall on its side are scatter points over horizontal bars. Points are
    /// placed by an X across the page and a Y up it, whichever way the bars run, and never stand
    /// on one another.
    /// </summary>
    [Fact]
    public void ScatterPointsBesideHorizontalBarsAreNeitherTurnedNorStacked()
    {
        ChartDrawing drawing = Place(new ChartPlot
        {
            Direction = ChartBarDirection.Bar,
            IsStacked = true,
            Categories = ["a", "b"],
            ValueScale = new ChartScaleRequest(0.0, 100.0),
            SecondaryValueScale = new ChartScaleRequest(0.0, 1.0),
            Series =
            [
                new ChartSeries("bars", [40.0, 60.0], Red),
                new ChartSeries("one", [0.75], Green, Kind: ChartPlotKind.Scatter)
                    { AxisIndex = 1, XValues = [20.0], Marker = ChartMarker.Circle, HasLine = false },
                new ChartSeries("two", [0.25], Blue, Kind: ChartPlotKind.Scatter)
                    { AxisIndex = 1, XValues = [80.0], Marker = ChartMarker.Circle, HasLine = false },
            ],
        });

        (double X, double Y) At(Colour colour)
        {
            DocRect mark = Filled(drawing, colour);
            DocRect area = drawing.PlotArea;
            return (
                (double)(mark.Left + (mark.Width / 2) - area.Left).Emu / area.Width.Emu,
                (double)(area.Bottom - mark.Top - (mark.Height / 2)).Emu / area.Height.Emu);
        }

        At(Green).X.ShouldBe(0.2, 0.01);
        At(Green).Y.ShouldBe(0.75, 0.01);
        At(Blue).X.ShouldBe(0.8, 0.01);
        At(Blue).Y.ShouldBe(0.25, 0.01);
    }

    /// <summary>An axis whose line is turned off keeps its labels and loses its stroke.</summary>
    [Fact]
    public void AHiddenAxisLineIsNotDrawn()
    {
        ChartPlot plot = new()
        {
            Categories = ["a", "b"],
            ValueAxisLine = new ChartGrid(Blue),
            CategoryAxisLine = new ChartGrid(Green),
            Series = [new ChartSeries("s", [1.0, 2.0], Red)],
        };

        ChartDrawing hidden = Place(plot with
        {
            ValueAxisLine = new ChartGrid(Blue, IsHidden: true),
            CategoryAxisLine = new ChartGrid(Green, IsHidden: true),
        });

        Place(plot).Lines.ShouldContain(line => line.Colour == Blue);
        Place(plot).Lines.ShouldContain(line => line.Colour == Green);
        hidden.Lines.ShouldNotContain(line => line.Colour == Blue || line.Colour == Green);
        HasLabel(hidden, "a").ShouldBeTrue();
    }
}
