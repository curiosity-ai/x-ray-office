using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>A continuation repeats the headings even above an unbreakable row that fits only without them.</summary>
/// <remarks>
/// That is 26.8.4.1's result, for a table of these heights and for the two <c>ESPN-R - MCF</c> manuals, whose
/// rows lose nothing by it. 27.2 leaves the headings off (f0e78f28ee6); port that together with the move to 27.2.
/// </remarks>
public sealed class RepeatedHeadingRoomTests
{
    [Fact]
    public void ARowThatFitsOnlyWithoutTheHeadingsStillGetsThem()
    {
        WordProcessingPages pages = MiniDocx.Layout(
            $"""
             <w:tbl><w:tblPr><w:tblW w:w="9000" w:type="dxa"/><w:tblLayout w:type="fixed"/></w:tblPr>
             <w:tblGrid><w:gridCol w:w="9000"/></w:tblGrid>
             {Row(3000, "<w:tblHeader/>")}{Row(600)}{Row(11000, "<w:cantSplit/>")}{Row(600)}</w:tbl>
             """);

        pages.Pages[1].Tables.Single().Cells.Select(cell => cell.Row).Distinct().ShouldBe([0, 2]);
    }

    private static string Row(int height, string properties = "")
        => $"""
            <w:tr><w:trPr>{properties}<w:trHeight w:val="{height}" w:hRule="atLeast"/></w:trPr>
            <w:tc><w:tcPr><w:tcW w:w="9000" w:type="dxa"/></w:tcPr><w:p><w:r><w:t>x</w:t></w:r></w:p></w:tc></w:tr>
            """;
}
