using XRay.Office.Core.Charts;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using Shouldly;

namespace XRay.Office.Core.Tests;

/// <summary>Where a legend stands, and who is in it.</summary>
public class ChartLegendPlacementTests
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
    private static ChartPlot Two(params string[] names) => new()
    {
        Categories = ["a", "b"],
        Legend = ChartLegendPosition.Right,
        Series =
        [
            .. names.Select((name, at) => new ChartSeries(name, [1.0, 2.0], at == 0 ? Red : Green)),
        ],
    };

    private static ChartLabel? Entry(ChartDrawing drawing, string name)
        => drawing.Labels.Where(label => label.Text == name).Select(label => (ChartLabel?)label).FirstOrDefault();

    [Fact]
    public void AStatedCornerPutsTheLegendThere()
    {
        ChartDrawing drawing = Place(Two("north", "south") with
        {
            LegendPlacement = new ChartLegendPlacement((0.25, 0.5), null),
        });

        DocPoint at = Entry(drawing, "north")!.Value.At;
        at.X.Points.ShouldBeInRange(100.0, 140.0);
        at.Y.Points.ShouldBeInRange(150.0, 170.0);
    }

    [Fact]
    public void ALegendOverThePlotTakesNoRoomFromIt()
    {
        ChartPlot plot = Two("north", "south");

        Place(plot with { LegendOverlaps = true }).PlotArea.Width
            .ShouldBeGreaterThan(Place(plot).PlotArea.Width + Length.FromPoints(20));
    }

    [Fact]
    public void ASeriesTakenOutOfTheLegendIsStillDrawn()
    {
        ChartPlot plot = Two("north", "south");
        ChartDrawing drawing = Place(plot with
        {
            Series = [plot.Series[0], plot.Series[1] with { InLegend = false }],
        });

        Entry(drawing, "north").ShouldNotBeNull();
        Entry(drawing, "south").ShouldBeNull();
        drawing.Shapes.ShouldContain(shape => shape.Fill == Green);
    }

    [Fact]
    public void ASliceTakenOutOfTheLegendIsStillDrawn()
    {
        ChartDrawing drawing = Place(new ChartPlot
        {
            Kind = ChartPlotKind.Pie,
            Legend = ChartLegendPosition.Right,
            Categories = ["first", "second"],
            Series =
            [
                new ChartSeries("s", [1.0, 2.0], PointFills: [Red, Green]) { PointsNotInLegend = [true, false] },
            ],
        });

        Entry(drawing, "first").ShouldBeNull();
        Entry(drawing, "second").ShouldNotBeNull();
        drawing.Shapes.ShouldContain(shape => shape.Fill == Red);
    }

    /// <summary>A legend beside the plot takes three tenths of the chart at most, and wraps.</summary>
    [Fact]
    public void ALongNameWrapsRatherThanTakingThePlotsRoom()
    {
        ChartDrawing drawing = Place(Two(
            "Runway incursions and excursions with a report", "Runway incursions without any report"));

        drawing.PlotArea.Width.ShouldBeGreaterThan(Frame.Width * 0.55);
        drawing.Labels.ShouldContain(label => label.Text.StartsWith("Runway", StringComparison.Ordinal)
                                              && label.Text.Length < 30);
    }

    [Fact]
    public void AFramedLegendHasItsBox()
    {
        ChartDrawing drawing = Place(Two("north") with
        {
            LegendFrame = new ChartLabelFrame(Blue, Green, Length.FromPoints(1)),
        });

        drawing.Shapes.ShouldContain(shape => shape.Fill == Blue && shape.Line == Green);
    }

    [Fact]
    public void AStatedCornerPutsTheTitleThere()
    {
        ChartPlot plot = Two("north") with { Title = "Growth" };

        ChartLabel plain = Entry(Place(plot), "Growth")!.Value;
        ChartLabel moved = Entry(Place(plot with { TitlePosition = (0.05, 0.02) }), "Growth")!.Value;

        moved.At.X.ShouldBeLessThan(plain.At.X - Length.FromPoints(50));
    }

    /// <summary>A symbol larger than the key is drawn at the key's size, clear of the name.</summary>
    [Fact]
    public void ALargeSymbolIsDrawnInTheKeyAtTheKeysSize()
    {
        ChartDrawing drawing = Place(new ChartPlot
        {
            Kind = ChartPlotKind.Line,
            Categories = ["a", "b"],
            Legend = ChartLegendPosition.Right,
            Series =
            [
                new ChartSeries("s", [1.0, 2.0], Red)
                    { Marker = ChartMarker.Circle, MarkerSize = Length.FromPoints(30), HasLine = false },
            ],
        });

        Length[] widths =
        [
            .. drawing.Shapes.Where(shape => shape.Fill == Red)
                .Select(shape => shape.Path.Commands.Where(c => c.Verb != PathVerb.Close).ToList())
                .Select(path => path.Max(c => c.Point.X) - path.Min(c => c.Point.X)),
        ];

        widths.Max().Points.ShouldBe(30.0, 0.5);
        widths.Min().Points.ShouldBeLessThan(10.0);
    }
}
