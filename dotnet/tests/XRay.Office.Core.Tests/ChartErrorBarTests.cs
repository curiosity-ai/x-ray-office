using XRay.Office.Core.Charts;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using Shouldly;

namespace XRay.Office.Core.Tests;

/// <summary>Error bars: how long, which way, and what is drawn at the end.</summary>
public class ChartErrorBarTests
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

    private static ChartDrawing With(ChartErrorBars bars, params double?[] values) => Place(new ChartPlot
    {
        Categories = [.. values.Select((_, at) => $"c{at}")],
        ValueScale = new ChartScaleRequest(-100.0, 100.0, 50.0),
        Series = [new ChartSeries("s", values, Red) { ErrorBars = [bars with { Line = Blue }] }],
    });

    /// <summary>The bars are one path of separate strokes.</summary>
    private static IEnumerable<(DocPoint From, DocPoint To)> Strokes(ChartDrawing drawing)
        => drawing.Shapes.Where(shape => shape.Line == Blue)
            .SelectMany(shape => shape.Path.Commands.Chunk(2))
            .Select(pair => (pair[0].Point, pair[1].Point));

    /// <summary>The bar's reach in axis units, largest first, of every upright stroke.</summary>
    private static (double Low, double High)[] Reaches(ChartDrawing drawing)
    {
        DocRect area = drawing.PlotArea;
        double At(Length y) => 100.0 - (200.0 * (y - area.Top).Emu / area.Height.Emu);

        return
        [
            .. Strokes(drawing)
                .Where(line => line.From.X == line.To.X)
                .Select(line => (At(line.From.Y), At(line.To.Y)))
                .Select(pair => (Math.Min(pair.Item1, pair.Item2), Math.Max(pair.Item1, pair.Item2))),
        ];
    }

    private static double Lowest(ChartDrawing drawing) => Reaches(drawing).Min(reach => reach.Low);

    private static double Highest(ChartDrawing drawing) => Reaches(drawing).Max(reach => reach.High);

    [Fact]
    public void AFixedBarReachesTheSameDistanceBothWays()
    {
        ChartDrawing drawing = With(new ChartErrorBars { Value = 20.0 }, 40.0);

        Lowest(drawing).ShouldBe(20.0, 0.5);
        Highest(drawing).ShouldBe(60.0, 0.5);
    }

    [Fact]
    public void ACustomBarTakesEachPointsOwnLength()
    {
        ChartDrawing drawing = With(
            new ChartErrorBars
            {
                Source = ChartErrorSource.Custom, ShowsMinus = false, Plus = [10.0, 30.0],
            },
            40.0, 40.0);

        Reaches(drawing).Select(reach => Math.Round(reach.High)).ShouldBe([50.0, 70.0], ignoreOrder: true);
        Lowest(drawing).ShouldBe(40.0, 0.5);
    }

    /// <summary>
    /// Minus a hundred per cent is how a timeline drops a line from its milestone to its axis, on
    /// either side of it.
    /// </summary>
    [Theory]
    [InlineData(60.0)]
    [InlineData(-60.0)]
    public void MinusAHundredPerCentEndsAtZeroWhicheverSideThePointIsOn(double value)
    {
        ChartDrawing drawing = With(
            new ChartErrorBars
            {
                Source = ChartErrorSource.Percentage, Value = 100.0, ShowsPlus = false,
            },
            value);

        Lowest(drawing).ShouldBe(Math.Min(0.0, value), 0.5);
        Highest(drawing).ShouldBe(Math.Max(0.0, value), 0.5);
    }

    [Fact]
    public void AStandardDeviationIsThatOfTheWholeSeries()
    {
        ChartDrawing drawing = With(
            new ChartErrorBars { Source = ChartErrorSource.StandardDeviation, Value = 2.0, ShowsMinus = false },
            10.0, 30.0);

        // Two deviations of 10 above the mean, wherever the point is.
        Highest(drawing).ShouldBe(40.0, 0.5);
        Lowest(drawing).ShouldBe(20.0, 0.5);
    }

    [Fact]
    public void ABarWithoutCapsIsOneStroke()
    {
        int Caps(bool caps) => Strokes(With(new ChartErrorBars { Value = 20.0, HasCaps = caps }, 40.0))
            .Count(line => line.From.Y == line.To.Y);

        Caps(true).ShouldBe(2);
        Caps(false).ShouldBe(0);
    }

    [Fact]
    public void AHorizontalBarOfAScatterChartRunsAlongX()
    {
        ChartDrawing drawing = Place(new ChartPlot
        {
            Kind = ChartPlotKind.Scatter,
            Series =
            [
                new ChartSeries("s", [1.0, 2.0], Line: Red)
                {
                    XValues = [1.0, 5.0],
                    ErrorBars = [new ChartErrorBars { AlongX = true, Value = 1.0, Line = Blue, HasCaps = false }],
                },
            ],
        });

        (DocPoint From, DocPoint To)[] bars = [.. Strokes(drawing)];
        bars.ShouldNotBeEmpty();
        bars.ShouldAllBe(line => line.From.Y == line.To.Y);
    }

    /// <summary>Dates out of order take their error lengths with them.</summary>
    [Fact]
    public void SortingADateAxisMovesTheErrorValues()
    {
        ChartDateAxis axis = ChartDateScale.Resolve([200.0, 100.0])!;

        ChartSeries sorted = ChartDateScale.SortByDate(axis, ["b", "a"],
        [
            new ChartSeries("s", [2.0, 1.0])
            {
                ErrorBars = [new ChartErrorBars { Source = ChartErrorSource.Custom, Plus = [20.0, 10.0] }],
            },
        ]).Series[0];

        sorted.Values.ShouldBe([1.0, 2.0]);
        sorted.ErrorBars![0].Plus.ShouldBe([10.0, 20.0]);
    }

    /// <summary>A sequence that counts how often it is read from end to end.</summary>
    private sealed class Counted(int count) : IReadOnlyList<double?>
    {
        public int Passes { get; private set; }

        public int Count => count;

        public double? this[int index] => index % 7;

        public IEnumerator<double?> GetEnumerator()
        {
            Passes++;
            return Enumerable.Range(0, count).Select(at => (double?)(at % 7)).GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Theory]
    [InlineData(ChartErrorSource.StandardDeviation)]
    [InlineData(ChartErrorSource.StandardError)]
    [InlineData(ChartErrorSource.Margin)]
    public void AStatisticIsTakenOnceAndNotForEveryPoint(ChartErrorSource source)
    {
        Counted values = new(2000);

        Place(new ChartPlot
        {
            ValueScale = new ChartScaleRequest(-100.0, 100.0, 50.0),
            Series =
            [
                new ChartSeries("s", values, Red)
                {
                    ErrorBars = [new ChartErrorBars { Source = source, Value = 1.0, Line = Blue }],
                },
            ],
        }).Shapes.ShouldContain(shape => shape.Line == Blue);

        values.Passes.ShouldBeLessThan(200);
    }

    private sealed class CountingRuler : IChartTextMeasurer
    {
        public long Characters { get; private set; }

        public DocSize Measure(string text, Length size, string? family, bool bold)
        {
            Characters += text.Length;
            return new(size * (0.5 * text.Length), size * 1.15);
        }
    }

    /// <summary>A category that is one word of eight thousand characters, beside a slice.</summary>
    [Fact]
    public void ALongWordInAPieLabelIsNotMeasuredOncePerCharacter()
    {
        CountingRuler ruler = new();

        ChartLayout.Place(
            new ChartPlot
            {
                Kind = ChartPlotKind.Pie,
                Categories = [new string('x', 8000), "b"],
                Series =
                [
                    new ChartSeries("s", [1.0, 1.0], Red)
                    {
                        Label = new ChartDataLabel { ShowCategory = true, Placement = ChartLabelPlacement.BestFit },
                    },
                ],
            },
            Frame, ruler);

        ruler.Characters.ShouldBeLessThan(5_000_000);
    }
}
