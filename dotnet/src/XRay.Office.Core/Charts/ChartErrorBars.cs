using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;

namespace XRay.Office.Core.Charts;

/// <summary>How the length of an error bar is arrived at — <c>c:errValType</c>.</summary>
public enum ChartErrorSource
{
    /// <summary>The same amount for every point.</summary>
    Fixed,

    /// <summary>A percentage of each point's own value.</summary>
    Percentage,

    /// <summary>A multiple of the standard deviation, about the <em>mean</em> of the series.</summary>
    StandardDeviation,

    /// <summary>The standard error of the series.</summary>
    StandardError,

    /// <summary>A length of its own for each point, read from a sequence.</summary>
    Custom,

    /// <summary>The variance of the series — OpenDocument's <c>variance</c>.</summary>
    Variance,

    /// <summary>A percentage of the series' largest value — OpenDocument's <c>error-margin</c>.</summary>
    Margin,
}

/// <summary>One set of error bars on a series: <c>c:errBars</c>.</summary>
/// <remarks>
/// More than a statistical note. A timeline draws each milestone's stem as a minus bar down to the
/// axis, a Gantt chart draws its tasks as thick X bars, and an older waterfall template draws its
/// columns as Y bars 25 points wide, so a chart whose error bars are left out can lose everything
/// it shows.
/// </remarks>
public sealed record ChartErrorBars
{
    /// <summary>Whether the bars run along X (<c>c:errDir val="x"</c>) rather than along Y.</summary>
    public bool AlongX { get; init; }

    /// <summary>Whether the bar towards larger values is drawn.</summary>
    public bool ShowsPlus { get; init; } = true;

    /// <summary>Whether the bar towards smaller values is drawn.</summary>
    public bool ShowsMinus { get; init; } = true;

    /// <summary>What the lengths come from.</summary>
    public ChartErrorSource Source { get; init; }

    /// <summary>The amount, the percentage or the multiple, whichever the source takes.</summary>
    public double Value { get; init; }

    /// <summary>
    /// The amount or percentage of the minus bar where it differs, or null for
    /// <see cref="Value"/>. OpenDocument states the two apart.
    /// </summary>
    public double? MinusValue { get; init; }

    /// <summary>The plus lengths of <see cref="ChartErrorSource.Custom"/>, point by point.</summary>
    public IReadOnlyList<double?>? Plus { get; init; }

    /// <summary>The minus lengths of <see cref="ChartErrorSource.Custom"/>, point by point.</summary>
    public IReadOnlyList<double?>? Minus { get; init; }

    /// <summary>Whether the bars end in a cross line — the opposite of <c>c:noEndCap</c>.</summary>
    public bool HasCaps { get; init; } = true;

    /// <summary>Whether there is a line to draw at all.</summary>
    public bool HasLine { get; init; } = true;

    /// <summary>The line's colour, or null for black.</summary>
    public Colour? Line { get; init; }

    /// <summary>The line's width; zero is a hairline.</summary>
    public Length LineWidth { get; init; }

    /// <summary>The line's dashes, or null for a solid one.</summary>
    public IReadOnlyList<Length>? DashPattern { get; init; }

    /// <summary>How the line ends.</summary>
    public LineCap LineCap { get; init; } = LineCap.Butt;

    /// <summary>
    /// How far the bars reach from a point, in the axis' own units. Null for a side that is not
    /// drawn, because it is switched off or because its sequence states nothing there.
    /// </summary>
    /// <param name="values">The series' values along the bars' own direction.</param>
    /// <param name="index">Which point.</param>
    /// <remarks>
    /// <c>lcl_getErrorBarLogicLength</c> (<c>VSeriesPlotter.cxx</c>:770-860) with
    /// <c>StatisticsHelper</c>'s population variance. Two departures from it, both towards the file:
    /// it draws one standard deviation whatever <c>c:val</c> asks for, and it gives a one-value
    /// custom sequence to the first point only, where Excel gives a single value to every point.
    /// </remarks>
    internal (double? Plus, double? Minus) LengthsAt(IReadOnlyList<double?> values, int index)
    {
        double? plus = null;
        double? minus = null;

        switch (Source)
        {
            case ChartErrorSource.Fixed:
                plus = Value;
                minus = MinusValue ?? Value;
                break;

            case ChartErrorSource.Percentage:
                // Signed: minus a hundred per cent of a negative value ends at zero, as it does for
                // a positive one, which is how a timeline drops a line to its axis.
                if (index >= 0 && index < values.Count && values[index] is { } own)
                {
                    plus = own * Value / 100.0;
                    minus = own * (MinusValue ?? Value) / 100.0;
                }

                break;

            case ChartErrorSource.Margin:
            {
                double largest = double.NegativeInfinity;
                foreach (double? value in values)
                    if (value is { } number && double.IsFinite(number)) largest = Math.Max(largest, number);

                plus = largest * Value / 100.0;
                minus = largest * (MinusValue ?? Value) / 100.0;
                break;
            }

            case ChartErrorSource.Custom:
                plus = Stated(Plus, index);
                minus = Stated(Minus, index);
                break;

            default:
            {
                if (Statistics(values) is not { } known) break;

                double deviation = Math.Sqrt(known.Variance);
                plus = Source switch
                {
                    ChartErrorSource.StandardDeviation => deviation * Value,
                    ChartErrorSource.StandardError => deviation / Math.Sqrt(known.Count),
                    _ => known.Variance,
                };
                minus = plus;
                break;
            }
        }

        return (ShowsPlus ? Finite(plus) : null, ShowsMinus ? Finite(minus) : null);

        static double? Finite(double? value)
            => value is { } number && double.IsFinite(number) ? number : null;

        static double? Stated(IReadOnlyList<double?>? lengths, int index)
            => lengths is null || index < 0 ? null
                : lengths.Count == 1 ? lengths[0]
                : index < lengths.Count ? lengths[index] : null;
    }

    /// <summary>The mean of a sequence and its population variance, or null when it is empty.</summary>
    internal static (int Count, double Mean, double Variance)? Statistics(IReadOnlyList<double?> values)
    {
        int count = 0;
        double sum = 0.0;

        foreach (double? value in values)
        {
            if (value is not { } number || !double.IsFinite(number)) continue;
            count++;
            sum += number;
        }

        if (count == 0) return null;

        double mean = sum / count;
        double squares = 0.0;

        foreach (double? value in values)
            if (value is { } number && double.IsFinite(number)) squares += (number - mean) * (number - mean);

        return (count, mean, squares / count);
    }
}

public sealed partial record ChartSeries
{
    /// <summary>The series' error bars: none, one set, or one for each direction.</summary>
    public IReadOnlyList<ChartErrorBars>? ErrorBars { get; init; }
}
