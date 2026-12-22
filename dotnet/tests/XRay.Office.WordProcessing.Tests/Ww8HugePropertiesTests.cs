using System.Buffers.Binary;
using Shouldly;
using XRay.Office.WordProcessing.Ww8;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>Paragraph properties too long for their page, which stand in the <c>Data</c> stream.</summary>
public class Ww8HugePropertiesTests
{
    /// <summary>Twenty-nine thousand paragraphs that all point at one 64 KB record: two thousand million bytes.</summary>
    [Fact]
    public void ARecordManyParagraphsPointAtIsNotCopiedForEachOfThem()
    {
        const int runs = 29, pages = 1000, length = ushort.MaxValue;

        byte[] data = new byte[2 + length];
        BinaryPrimitives.WriteUInt16LittleEndian(data, length);

        byte[] page = new byte[512];
        for (int i = 0; i <= runs; i++) BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(4 * i), i * 10);
        for (int i = 0; i < runs; i++) page[(4 * (runs + 1)) + (i * 13)] = 250;
        page[501] = 4; // four words: the style, the sprm and the offset, which is nought
        BinaryPrimitives.WriteUInt16LittleEndian(page.AsSpan(504), 0x6646);
        page[511] = runs;

        byte[] index = new byte[(4 * (pages + 1)) + (4 * pages)];

        long before = GC.GetAllocatedBytesForCurrentThread();
        Ww8FormattingTable table = Ww8FormattingTable.Parse(index, page, paragraphs: true, data);
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(64L << 20);

        table.Find(0).IsEmpty.ShouldBeFalse();

        // One page of them is within what the stream can answer for.
        Ww8FormattingTable.Parse(new byte[12], page, paragraphs: true, data).Find(0).Length.ShouldBe(2 + length);
    }
}
