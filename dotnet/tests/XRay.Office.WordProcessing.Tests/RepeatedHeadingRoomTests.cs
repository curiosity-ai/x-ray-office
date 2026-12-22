using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A row that may not break, and fits a page only without the repeated headings, gets one without them.
/// </summary>
/// <remarks>
/// LibreOffice from 27.2 (f0e78f28ee6, cool#16066). 26.8.4.1 puts the row under the headings and clips what
/// reaches past the page. The page counts and tops below are 27.2 beta 1's for the same tables.
/// </remarks>
public sealed class RepeatedHeadingRoomTests
{
    [Fact]
    public void ARowThatNeedsTheWholePageGetsOneWithoutTheHeadings()
    {
        WordProcessingPages pages = MiniDocx.Layout(Table(
            Row(3000, heading: true), Row(600), Row(11000, unbroken: true), Row(600)));

        pages.Pages.Count.ShouldBe(2);

        PlacedTable second = pages.Pages[1].Tables.Single();
        second.Cells.ShouldNotContain(cell => cell.Row == 0);
        second.Cells.Select(cell => cell.Row).Distinct().ShouldBe([2, 3]);
        second.Cells.Max(cell => cell.Area.Bottom).ShouldBeLessThanOrEqualTo(pages.Pages[1].BodyArea.Bottom);
    }

    [Fact]
    public void TheHeadingsReturnOnThePageAfter()
    {
        WordProcessingPages pages = MiniDocx.Layout(Table(
            Row(3000, heading: true), Row(600), Row(11000, unbroken: true), Row(4000), Row(4000)));

        pages.Pages.Count.ShouldBe(3);
        pages.Pages[1].Tables.Single().Cells.ShouldNotContain(cell => cell.Row == 0);
        pages.Pages[2].Tables.Single().Cells.ShouldContain(cell => cell.Row == 0);
    }

    [Theory]
    [InlineData(9000, true)]   // fits under the headings
    [InlineData(11000, false)] // may break
    [InlineData(14000, true)]  // taller than the page, so broken whatever it says
    public void AnyOtherRowKeepsThem(int height, bool unbroken)
    {
        WordProcessingPages pages = MiniDocx.Layout(Table(
            Row(3000, heading: true), Row(9000), Row(height, unbroken: unbroken), Row(600)));

        pages.Pages[1].Tables.Single().Cells.ShouldContain(cell => cell.Row == 0);
    }

    private static string Table(params string[] rows)
        => $"""
            <w:tbl><w:tblPr><w:tblW w:w="9000" w:type="dxa"/><w:tblLayout w:type="fixed"/></w:tblPr>
            <w:tblGrid><w:gridCol w:w="9000"/></w:tblGrid>{string.Concat(rows)}</w:tbl>
            """;

    private static string Row(int height, bool heading = false, bool unbroken = false)
        => $"""
            <w:tr><w:trPr>{(unbroken ? "<w:cantSplit/>" : "")}<w:trHeight w:val="{height}" w:hRule="atLeast"/>
            {(heading ? "<w:tblHeader/>" : "")}</w:trPr>
            <w:tc><w:tcPr><w:tcW w:w="9000" w:type="dxa"/></w:tcPr><w:p><w:r><w:t>x</w:t></w:r></w:p></w:tc></w:tr>
            """;
}
