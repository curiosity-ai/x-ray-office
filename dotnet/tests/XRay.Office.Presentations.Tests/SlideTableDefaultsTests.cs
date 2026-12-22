using XRay.Office.Core.Graphics;
using XRay.Office.Presentations.Layout;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// What a table takes when it does not state it: its width, its rules, its characters.
/// </summary>
/// <remarks>Every number is what LibreOffice 26.8.4.1 draws for the same markup.</remarks>
public class SlideTableDefaultsTests
{
    private const string NoStyle = "<a:tblPr/>";

    private static string Table(
        string cell = "", string properties = NoStyle, double frameWidth = 300, string run = "sz=\"1200\"")
    {
        string cells = string.Concat(Enumerable.Range(0, 3).Select(column =>
            $"<a:tc><a:txBody><a:bodyPr/><a:p><a:r><a:rPr lang=\"en-US\" {run}/><a:t>c</a:t></a:r></a:p></a:txBody>"
            + $"<a:tcPr>{(column == 0 ? cell : "")}</a:tcPr></a:tc>"));

        return "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"4\" name=\"t\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + SyntheticSlide.Transform(50, 60, frameWidth, 80).Replace("a:xfrm", "p:xfrm", StringComparison.Ordinal)
            + "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"><a:tbl>"
            + properties + "<a:tblGrid>" + string.Concat(Enumerable.Repeat($"<a:gridCol w=\"{SyntheticSlide.Emu(100)}\"/>", 3))
            + "</a:tblGrid>"
            + string.Concat(Enumerable.Repeat($"<a:tr h=\"{SyntheticSlide.Emu(40)}\">{cells}</a:tr>", 2))
            + "</a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
    }

    private static List<PlacedShape> Rules(LaidOutSlide slide)
        => [.. slide.Shapes.Where(shape => shape.Line is not null)];

    private static (double Left, double Top, double Right, double Bottom) Extent(PlacedShape rule)
    {
        List<PathCommand> ends = [.. rule.Outline.Commands];
        return (
            ends.Min(end => end.Point.X.Points), ends.Min(end => end.Point.Y.Points),
            ends.Max(end => end.Point.X.Points), ends.Max(end => end.Point.Y.Points));
    }

    [Theory]
    [InlineData(300)]
    [InlineData(120)]   // Narrower than the first two columns.
    [InlineData(500)]
    public void ATableIsAsWideAsItsGridWhateverItsFrameSays(double frameWidth)
    {
        List<PlacedShape> rules = Rules(SyntheticSlide.LayOut(Table(frameWidth: frameWidth)));

        rules.Min(rule => Extent(rule).Left).ShouldBe(50, 1);
        rules.Max(rule => Extent(rule).Right).ShouldBe(350, 1);
    }

    [Theory]
    [InlineData(NoStyle)]
    [InlineData("<a:tblPr><a:tableStyleId>{00000000-1111-2222-3333-444444444444}</a:tableStyleId></a:tblPr>")]
    public void ATableWithNoKnownStyleHasBlackRules(string properties)
    {
        // Four verticals and three horizontals, a point wide.
        List<PlacedShape> rules = Rules(SyntheticSlide.LayOut(Table(properties: properties)));

        rules.Count.ShouldBe(7);
        rules.ShouldAllBe(rule => rule.Line!.Paint == Paint.Solid(Colour.Black));
        rules.ShouldAllBe(rule => Math.Abs(rule.Line!.Width.Points - 1) < 0.2);
    }

    [Fact]
    public void AnEdgeStatedAsNoFillIsNotRuled()
    {
        List<PlacedShape> rules = Rules(SyntheticSlide.LayOut(
            Table(cell: "<a:lnL w=\"12700\"><a:noFill/></a:lnL>")));

        // The left border of both rows is gone, and the other six lines are not.
        rules.Count.ShouldBe(6);
        rules.Count(rule => Extent(rule).Bottom > Extent(rule).Top + 1).ShouldBe(3);
    }

    [Fact]
    public void ACellsTextInheritsTheMastersOtherStyle()
    {
        LaidOutSlide slide = SyntheticSlide.LayOut(
            Table(run: ""),
            "<p:otherStyle><a:lvl1pPr><a:defRPr sz=\"3300\"><a:solidFill><a:srgbClr val=\"C00000\"/></a:solidFill></a:defRPr></a:lvl1pPr></p:otherStyle>");

        PlacedGlyphRun run = slide.Shapes.First(shape => shape.Text is not null).Text!.Runs[0];
        run.Run.FontSize.Points.ShouldBe(33, 0.01);
        run.Colour.ShouldBe(Colour.FromRgb(0xC00000));
    }
}
