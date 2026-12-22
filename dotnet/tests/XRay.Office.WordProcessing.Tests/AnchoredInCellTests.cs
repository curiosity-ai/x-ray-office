using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// An object anchored in a table cell and laid out in it: its page is the cell.
/// </summary>
/// <remarks>
/// <c>GraphicImport::lcl_attribute</c> and <c>environmentofanchoredobject.cxx</c>. A logo in the second
/// column of a two-column masthead, stated 0 from the page, was drawn over the first column (words-09).
/// </remarks>
public sealed class AnchoredInCellTests
{
    /// <summary>The second cell starts 144 pt into the text, and the text 72 pt into the page.</summary>
    private const double Cell = 72 + 144;

    /// <summary>
    /// Across: "page" is the cell's edge, "column" the paragraph in it. Before Word 2013 a table's
    /// <em>text</em> starts at its indent, so its edges are a cell margin, 5.4 pt, further left.
    /// </summary>
    [Theory]
    [InlineData("page", "1", Cell - 5.4)]
    [InlineData("column", "1", Cell)]
    [InlineData("page", "0", 0)]
    public void AcrossThePageMeansAcrossTheCell(string from, string layoutInCell, double left)
        => Placed(Anchor(from, "page", layoutInCell, x: 0, y: 0), mode: 14).Area.X.Points.ShouldBe(left, 0.6);

    /// <summary>Down: "page" is the cell's own top, where its text starts.</summary>
    [Theory]
    [InlineData("1", 72 + 36)]
    [InlineData("0", 36)]
    public void DownThePageMeansDownTheCell(string layoutInCell, double top)
        => Placed(Anchor("column", "page", layoutInCell, x: 0, y: 36), mode: 14).Area.Y.Points.ShouldBe(top, 0.6);

    /// <summary>Word 2013 lays every object out in its cell, whatever the attribute says.</summary>
    [Fact]
    public void Word2013IgnoresTheAttribute()
        => Placed(Anchor("page", "page", "0", x: 0, y: 0), mode: 15).Area.X.Points.ShouldBe(Cell, 0.6);

    /// <summary>A wrapping object is held in the cell and one the text runs through is not.</summary>
    [Theory]
    [InlineData("<wp:wrapSquare wrapText=\"bothSides\"/>", Cell)]
    [InlineData("<wp:wrapNone/>", Cell - 50)]
    public void OnlyAWrappingObjectIsHeldInTheCell(string wrap, double left)
        => Placed(Anchor("page", "page", "1", x: -50, y: 0, wrap), mode: 15).Area.X.Points.ShouldBe(left, 0.6);

    private static PlacedFrame Placed(string anchor, int mode)
        => MiniDocx.Layout(
            $"""
            <w:tbl><w:tblPr><w:tblW w:w="5760" w:type="dxa"/><w:tblInd w:w="0" w:type="dxa"/>
              <w:tblLayout w:type="fixed"/></w:tblPr>
              <w:tblGrid><w:gridCol w:w="2880"/><w:gridCol w:w="2880"/></w:tblGrid>
              <w:tr><w:trPr><w:trHeight w:val="2880" w:hRule="exact"/></w:trPr>
                <w:tc><w:tcPr><w:tcW w:w="2880" w:type="dxa"/></w:tcPr><w:p><w:r><w:t>Left</w:t></w:r></w:p></w:tc>
                <w:tc><w:tcPr><w:tcW w:w="2880" w:type="dxa"/></w:tcPr><w:p>{anchor}</w:p></w:tc></w:tr>
            </w:tbl><w:p/>
            """,
            settings: $"""
                <w:compat><w:compatSetting w:name="compatibilityMode"
                 w:uri="http://schemas.microsoft.com/office/word" w:val="{mode}"/></w:compat>
                """).Pages[0].Frames.ShouldHaveSingleItem();

    private static string Anchor(
        string across, string down, string layoutInCell, int x, int y, string wrap = "<wp:wrapNone/>")
        => $"""
            <w:r><w:drawing>
              <wp:anchor xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing"
                         behindDoc="0" layoutInCell="{layoutInCell}" allowOverlap="1" simplePos="0"
                         relativeHeight="2" distT="0" distB="0" distL="0" distR="0">
                <wp:simplePos x="0" y="0"/>
                <wp:positionH relativeFrom="{across}"><wp:posOffset>{x * 12700}</wp:posOffset></wp:positionH>
                <wp:positionV relativeFrom="{down}"><wp:posOffset>{y * 12700}</wp:posOffset></wp:positionV>
                <wp:extent cx="457200" cy="228600"/>{wrap}<wp:docPr id="1" name="S"/>
                <a:graphic xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
                  <a:graphicData uri="http://schemas.microsoft.com/office/word/2010/wordprocessingShape">
                    <wps:wsp xmlns:wps="http://schemas.microsoft.com/office/word/2010/wordprocessingShape">
                      <wps:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="457200" cy="228600"/></a:xfrm>
                        <a:prstGeom prst="rect"/><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></wps:spPr>
                      <wps:bodyPr/></wps:wsp></a:graphicData></a:graphic>
              </wp:anchor></w:drawing></w:r>
            """;
}
