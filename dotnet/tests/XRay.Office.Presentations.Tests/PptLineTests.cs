using XRay.Office.Core.Documents;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Units;
using XRay.Office.Presentations.Layout;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// What a binary deck says about its lines beside their colour and width: the dashes, the caps, the
/// opacity and the arrowheads.
/// </summary>
/// <remarks>
/// The deck is LibreOffice 26.8.4.1's conversion of a DrawingML one. Its first slide has a solid, a
/// dashed, a finely dotted and a long-dash-dot-dot line three points wide; a round, a square and a
/// flat cap; a triangle, an oval and an open arrow, wide and short, on a line of four points; a
/// curved connector with a triangle; and a line at half opacity.
/// </remarks>
public class PptLineTests
{
    private static List<PlacedShape> Lines(LaidOutSlide slide)
        => [.. slide.Shapes.Where(shape => shape.Line is not null)];

    private static List<PlacedShape> Lines() => Lines(FeatureDeck.Slide("ppt-lines-and-tabs.ppt", 0));

    [Fact]
    public void ADashIsTheOneTheNumberNames()
    {
        List<PlacedShape> lines = Lines();

        Dashes(lines[0]).ShouldBeEmpty();
        Dashes(lines[1]).ShouldBe([4, 3]);
        Dashes(lines[2]).ShouldBe([1, 1]);
        Dashes(lines[3]).ShouldBe([8, 3, 1, 3, 1, 3]);

        // As multiples of the pen.
        static double[] Dashes(PlacedShape shape)
            => [.. (shape.Line!.DashPattern ?? []).Select(length => Math.Round(length.Points / shape.Line.Width.Points, 1))];
    }

    [Fact]
    public void ACapIsRoundSquareOrFlat()
        => Lines()[4..7].Select(shape => shape.Line!.Cap)
            .ShouldBe([LineCap.Round, LineCap.Square, LineCap.Butt]);

    /// <summary>A line that states no cap has a flat one, which is not the first of the three.</summary>
    [Fact]
    public void ALineThatStatesNoCapIsFlat()
    {
        // The deck states every cap, so each statement of a flat one is given the number of a
        // property nothing reads.
        byte[] deck = File.ReadAllBytes(Corpus.Require("ppt-lines-and-tabs.ppt"));
        ReadOnlySpan<byte> flat = [0xD7, 0x01, 2, 0, 0, 0];
        for (int at = 0; at + flat.Length <= deck.Length; at++)
        {
            if (deck.AsSpan(at, flat.Length).SequenceEqual(flat)) deck[at]++;
        }

        Lines(FeatureDeck.Slide(DocumentSource.FromBytes(deck, "deck.ppt"), 0))[0].Line!.Cap.ShouldBe(LineCap.Butt);
    }

    [Fact]
    public void AnArrowheadIsAShapeAtTheEndOfAShorterLine()
    {
        // The line and then its marker, three times. A short marker is two pens long and lies
        // over the line by a fifteenth of its width, which is five pens; an oval is centred on the end of it.
        List<PlacedShape> shapes = [.. FeatureDeck.Slide("ppt-lines-and-tabs.ppt", 0).Shapes.Skip(7).Take(6)];

        (double Shaft, double Tip, double Height)[] ends =
        [
            .. Enumerable.Range(0, 3).Select(index =>
            {
                PlacedShape line = shapes[index * 2];
                PlacedShape marker = shapes[(index * 2) + 1];
                marker.Line.ShouldBeNull();
                return (Right(line), Right(marker), Height(marker));
            }),
        ];

        ends[0].Shaft.ShouldBe(500 - 8 + (20 / 15.0), 0.1);
        ends[0].Tip.ShouldBe(500, 0.1);
        ends[0].Height.ShouldBe(20, 0.1);

        ends[1].Tip.ShouldBe(504, 0.1);

        // The binary open arrow's own proportions: three and a half pens long, six wide.
        ends[2].Shaft.ShouldBe(500 - 14 + (24 / 15.0), 0.1);
        ends[2].Tip.ShouldBe(500, 0.1);
        ends[2].Height.ShouldBe(24, 0.1);

        static double Right(PlacedShape shape)
            => shape.Outline.Commands.Max(command => command.Point.X.Points);

        static double Height(PlacedShape shape)
        {
            // A close carries no point of its own.
            double[] at = [.. shape.Outline.Commands
                .Where(command => command.Verb != PathVerb.Close).Select(command => command.Point.Y.Points)];
            return at.Max() - at.Min();
        }
    }

    [Fact]
    public void ALinesOpacityIsItsColours()
        => Lines()[^1].Line!.Paint.ShouldBeOfType<SolidPaint>().Colour.A.ShouldBe((byte)128);
}
