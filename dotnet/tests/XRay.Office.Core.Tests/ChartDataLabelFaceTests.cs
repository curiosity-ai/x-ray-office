using XRay.Office.Core.Charts;
using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using Shouldly;

namespace XRay.Office.Core.Tests;

/// <summary>The type a data label is set in, its box, and where it was dragged to.</summary>
public class ChartDataLabelFaceTests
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
    private static ChartPlot Column(ChartDataLabel label) => new()
    {
        Categories = ["a"],
        LabelColour = Blue,
        Series = [new ChartSeries("s", [7.25], Red) { Label = label }],
    };

    private static ChartLabel Seven(ChartDrawing drawing)
        => drawing.Labels.Single(label => label.Text == "7.25");

    private static readonly ChartDataLabel Value = new() { ShowValue = true };

    [Fact]
    public void ALabelKeepsTheColourSizeWeightAndFamilyItStates()
    {
        ChartLabel label = Seven(Place(Column(Value with
        {
            Face = new ChartLabelFace(Length.FromPoints(17), true, Green, "Serif"),
        })));

        label.Colour.ShouldBe(Green);
        label.Size.ShouldBe(Length.FromPoints(17));
        label.IsBold.ShouldBe(true);
        label.Family.ShouldBe("Serif");
    }

    [Fact]
    public void ABoxedLabelHasItsBoxBehindIt()
    {
        ChartDrawing drawing = Place(Column(Value with { Frame = new ChartLabelFrame(Green) }));

        ChartShape box = drawing.Shapes.Single(shape => shape.Fill == Green);
        List<DocPoint> corners = [.. box.Path.Commands.Where(c => c.Verb != PathVerb.Close).Select(c => c.Point)];
        Seven(drawing).At.X.ShouldBeInRange(corners.Min(p => p.X), corners.Max(p => p.X));
    }

    /// <summary>An offset is a fraction of the chart from where the label would stand.</summary>
    [Fact]
    public void ADraggedLabelMovesByThatFractionOfTheChart()
    {
        ChartLabel plain = Seven(Place(Column(Value)));
        ChartLabel dragged = Seven(Place(Column(Value with { Offset = (0.1, -0.05) })));

        (dragged.At.X - plain.At.X).Points.ShouldBe(40.0, 1.0);
        (dragged.At.Y - plain.At.Y).Points.ShouldBe(-15.0, 1.0);
    }

    /// <summary>The gap to a label beside a point starts at the edge of the point's symbol.</summary>
    [Fact]
    public void ALabelStandsClearOfALargeSymbol()
    {
        ChartLabel With(double size) => Seven(Place(new ChartPlot
        {
            Kind = ChartPlotKind.Line,
            Categories = ["a", "b", "c"],
            ValueScale = new ChartScaleRequest(0.0, 10.0),
            Series =
            [
                new ChartSeries("s", [7.25], Red)
                {
                    Marker = ChartMarker.Circle,
                    MarkerSize = Length.FromPoints(size),
                    Label = Value with { Placement = ChartLabelPlacement.Right },
                },
            ],
        }));

        (With(20).At.X - With(4).At.X).Points.ShouldBe(8.0, 0.1);
    }

    [Fact]
    public void ATrendlineIsDashedAsItStates()
    {
        ChartDrawing drawing = Place(new ChartPlot
        {
            Kind = ChartPlotKind.Line,
            Categories = ["a", "b", "c"],
            Series =
            [
                new ChartSeries("s", [1.0, 2.0, 4.0], Line: Red)
                {
                    Trendlines =
                    [
                        new ChartTrendline
                        {
                            Line = Green, DashPattern = [Length.FromPoints(1), Length.FromPoints(2)], LineCap = LineCap.Round,
                        },
                    ],
                },
            ],
        });

        bool dashed = drawing.Lines.Any(line => line.Colour == Green && line.DashPattern is { Count: 2 })
                      || drawing.Shapes.Any(shape => shape.Line == Green && shape.DashPattern is { Count: 2 });
        dashed.ShouldBeTrue();
    }
}
