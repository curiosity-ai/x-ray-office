using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;

namespace XRay.Office.Core.Charts;

/// <summary>
/// What a data label's text is set in. A null member is "not said", and takes the chart's.
/// </summary>
/// <remarks>
/// <strong>A label is formatted on its own, not with the chart's other labels.</strong> Every
/// <c>c:dLbls</c> and every <c>c:dLbl</c> has a <c>c:txPr</c> of its own, and a chart whose first
/// series is labelled in white on dark columns and whose second is labelled in black on pale ones
/// is ordinary. One colour for the chart makes one of the two unreadable.
/// </remarks>
/// <param name="Size">The em size.</param>
/// <param name="IsBold">Whether it is bold.</param>
/// <param name="Colour">The text's colour.</param>
/// <param name="Family">The family, or null for the chart's.</param>
public readonly record struct ChartLabelFace(
    Length? Size = null, bool? IsBold = null, Colour? Colour = null, string? Family = null)
{
    /// <summary>This face with whatever it leaves unsaid taken from another.</summary>
    /// <param name="wider">The face of the thing this label belongs to.</param>
    public ChartLabelFace Over(ChartLabelFace wider)
        => new(
            Size ?? wider.Size,
            IsBold ?? wider.IsBold,
            Colour ?? wider.Colour,
            Family ?? wider.Family);
}

/// <summary>The box behind a data label.</summary>
/// <param name="Fill">Its fill, or null for none.</param>
/// <param name="Line">Its outline, or null for none.</param>
/// <param name="LineWidth">The outline's width.</param>
public readonly record struct ChartLabelFrame(
    Colour? Fill, Colour? Line = null, Length LineWidth = default);

public sealed partial record ChartDataLabel
{
    /// <summary>What the text is set in, where the file says.</summary>
    public ChartLabelFace Face { get; init; }

    /// <summary>The box drawn behind the text, or null for none.</summary>
    public ChartLabelFrame? Frame { get; init; }

    /// <summary>
    /// How far the label was dragged from where it would stand, as fractions of the chart's width
    /// and height, or null when it was left alone.
    /// </summary>
    /// <remarks>
    /// OOXML's <c>c:dLbl/c:layout/c:manualLayout</c>, whose <c>x</c> and <c>y</c> are offsets from
    /// the automatic position and not positions
    /// (<c>VDataSeries::getLabelPosition</c>, <c>chart2/source/view/main/VDataSeries.cxx</c>).
    /// </remarks>
    public (double X, double Y)? Offset { get; init; }
}

public static partial class ChartLayout
{
    /// <summary>The space between a mark and the label beside it.</summary>
    /// <remarks>
    /// <c>nOffset = 100</c> in every plotter that offsets a label
    /// (<c>BarChart.cxx</c>, <c>AreaChart.cxx</c>), whatever size the label is set in.
    /// </remarks>
    private static readonly Length LabelGap = Length.FromMm100(100);

    /// <summary>What one data label is set in, with nothing left unsaid.</summary>
    private readonly record struct DataFace(Length Size, bool Bold, Colour Colour, string? Family)
    {
        public static DataFace Of(ChartPlot plot, ChartDataLabel label)
            => new(
                label.Face.Size is { } size && size > Length.Zero ? size : plot.DataLabelFont,
                label.Face.IsBold ?? plot.DataLabelBold,
                label.Face.Colour ?? plot.DataLabelColour,
                label.Face.Family);
    }

    /// <summary>One data label's text at a point, in its own face, with its own box and drag.</summary>
    private static ChartLabel DataLabel(
        ChartPlot plot, ChartDataLabel label, string text, DocPoint at, ChartLabelAnchor anchor)
    {
        DataFace face = DataFace.Of(plot, label);

        return new ChartLabel(
            text, at, anchor, face.Size, face.Colour, Family: face.Family, IsBold: face.Bold)
        {
            Frame = label.Frame,
            Offset = label.Offset,
        };
    }

    /// <summary>
    /// Moves every label that was dragged, and puts a box behind every one that has one.
    /// </summary>
    /// <remarks>
    /// Last, and in one place, because both need what the plotters are not told: the chart's own
    /// extent, which a drag is a fraction of, and the measured size of the text.
    /// </remarks>
    private static void SettleDataLabels(
        ChartPlot plot,
        DocRect frame,
        ChartText measurer,
        List<ChartShape> shapes,
        List<ChartLabel> labels)
    {
        for (int at = 0; at < labels.Count; at++)
        {
            ChartLabel label = labels[at];
            if (label.Frame is null && label.Offset is null) continue;

            if (label.Offset is { } drag)
            {
                label = label with
                {
                    At = new DocPoint(
                        label.At.X + (frame.Width * drag.X), label.At.Y + (frame.Height * drag.Y)),
                    Offset = null,
                };
            }

            if (label.Frame is { } box
                && (box.Fill is not null || box.Line is not null)
                && LabelExtent(label, measurer.For(label.Family), plot.IsLabelBold) is { } extent)
            {
                shapes.Add(new ChartShape(Rectangle(extent), box.Fill, box.Line, box.LineWidth));
            }

            labels[at] = label with { Frame = null };
        }
    }
}
