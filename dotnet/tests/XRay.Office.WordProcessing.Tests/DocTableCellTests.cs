using System.Buffers.Binary;
using XRay.Office.Core.Units;
using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// What a DOC table row states about its cells: where the definition is, where the text sits, and which
/// way it runs.
/// </summary>
public sealed class DocTableCellTests
{
    private const ushort InTable = 0x2416;
    private const ushort RowEnd = 0x2417;
    private const ushort TableDefinition = 0xD608;
    private const ushort RowHeight = 0x9407;
    private const ushort TextFlow = 0x7629;
    private const ushort HugeProperties = 0x6646;

    /// <summary>
    /// A row whose definition does not fit in a formatting page has it in the <c>Data</c> stream, and is
    /// a row all the same.
    /// </summary>
    /// <remarks>
    /// Unresolved, the row end mark is an ordinary paragraph and the row's cells run into the next row's:
    /// the first rows of a Wales Office return were drawn over one another (words-00).
    /// </remarks>
    [Fact]
    public void ARowsPropertiesAreReadFromTheDataStreamWhenThePageSaysSo()
    {
        byte[] end = RowProperties();

        MiniDoc document = new() { Data = [0, 0, 0, 0, (byte)end.Length, (byte)(end.Length >> 8), .. end] };
        document
            .Paragraph("A", MiniDoc.Sprm(InTable, 1), end: '\a')
            .Paragraph("B", MiniDoc.Sprm(InTable, 1), end: '\a')
            .Paragraph("", MiniDoc.Sprm32(HugeProperties, 4), end: '\a')
            .Paragraph("After");

        PageTable table = TableOf(document);

        table.Rows.Count.ShouldBe(1);
        table.Rows[0].Cells.Count.ShouldBe(2);
        table.ColumnWidths[0].Twips.ShouldBe(2000);
    }

    /// <summary>An offset past the end of the stream leaves the paragraph as the page has it.</summary>
    [Theory]
    [InlineData(0xFFFFFFFFu)]
    [InlineData(5u)]
    public void AnOffsetOutsideTheDataStreamIsIgnored(uint offset)
        => new MiniDoc { Data = [0, 0, 0, 0, 0xFF, 0xFF] }
            .Paragraph("A", MiniDoc.Sprm32(HugeProperties, offset))
            .Layout().Count.ShouldBe(1);

    /// <summary>A cell's descriptor states where its text sits in a taller row.</summary>
    [Theory]
    [InlineData(0x0000, VerticalTextAlignment.Top)]
    [InlineData(0x0080, VerticalTextAlignment.Middle)]
    [InlineData(0x0100, VerticalTextAlignment.Bottom)]
    public void TheDescriptorStatesTheVerticalAlignment(int flags, VerticalTextAlignment expected)
        => TableOf(Row(RowProperties(flags))).Rows[0].Cells[1].VerticalAlignment.ShouldBe(expected);

    /// <summary>And Word 97's descriptor states which way it runs.</summary>
    [Theory]
    [InlineData(0x0000, CellTextDirection.LeftToRight)]
    [InlineData(0x0004, CellTextDirection.TopToBottomRightToLeft)]
    [InlineData(0x000C, CellTextDirection.BottomToTopLeftToRight)]
    public void TheDescriptorStatesTheTextsDirection(int flags, CellTextDirection expected)
        => TableOf(Row(RowProperties(flags))).Rows[0].Cells[1].TextDirection.ShouldBe(expected);

    /// <summary><c>sprmTTextFlow</c> states it for a range of cells, and only for those.</summary>
    [Theory]
    [InlineData(3, CellTextDirection.BottomToTopLeftToRight)]
    [InlineData(5, CellTextDirection.TopToBottomRightToLeft)]
    [InlineData(4, CellTextDirection.LeftToRight)]
    public void ATextFlowTurnsTheCellsItNames(int code, CellTextDirection expected)
    {
        byte[] end = [.. RowProperties(), .. MiniDoc.Sprm(TextFlow, 1, 2, (byte)code, 0)];

        IReadOnlyList<PageTableCell> cells = TableOf(Row(end)).Rows[0].Cells;
        cells[0].TextDirection.ShouldBe(CellTextDirection.LeftToRight);
        cells[1].TextDirection.ShouldBe(expected);
    }

    private static MiniDoc Row(byte[] end) => new MiniDoc()
        .Paragraph("A", MiniDoc.Sprm(InTable, 1), end: '\a')
        .Paragraph("B", MiniDoc.Sprm(InTable, 1), end: '\a')
        .Paragraph("", end, end: '\a')
        .Paragraph("After");

    /// <summary>The sprms of a row end mark: two cells of 2000 and 3000 twips, half an inch tall.</summary>
    private static byte[] RowProperties(int secondCellFlags = 0)
    {
        byte[] definition = new byte[1 + (3 * 2) + (2 * 20)];
        definition[0] = 2;
        BinaryPrimitives.WriteInt16LittleEndian(definition.AsSpan(3), 2000);
        BinaryPrimitives.WriteInt16LittleEndian(definition.AsSpan(5), 5000);
        BinaryPrimitives.WriteUInt16LittleEndian(definition.AsSpan(7 + 20), (ushort)secondCellFlags);

        return
        [
            .. MiniDoc.Sprm(InTable, 1),
            .. MiniDoc.Sprm(RowEnd, 1),
            .. MiniDoc.Sprm16(RowHeight, 720),
            .. MiniDoc.Sprm(TableDefinition, [(byte)(definition.Length + 1), 0, .. definition]),
        ];
    }

    private static PageTable TableOf(MiniDoc document)
        => document.Layout().Blocks.OfType<PageTable>().ShouldHaveSingleItem();
}
