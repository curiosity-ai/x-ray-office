using System.Buffers.Binary;
using System.Text;
using XRay.Office.WordProcessing.Ww8;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A binary document's tables whose sizes are not true, as fuzzed files have them.
/// </summary>
public sealed class Ww8DamagedTableTests
{
    /// <summary>
    /// A table too short for one position holds nothing (<c>hang-2.doc</c> and three others of the
    /// LibreOffice test corpus, which escaped with <see cref="ArgumentOutOfRangeException"/>).
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(7)]
    public void ATableTooShortForAPositionIsEmpty(int length)
    {
        Ww8Plcf table = Ww8Plcf.Parse(new byte[length], recordSize: 4);

        table.Count.ShouldBe(0);
        table.IndexOf(0).ShouldBe(-1);
    }

    /// <summary>
    /// A piece that claims two thousand million characters is read as far as the stream goes, and no room is
    /// set aside for the rest (<c>ofz18554-1.doc</c>, which ran out of memory).
    /// </summary>
    [Fact]
    public void AnImpossibleRangeCostsWhatTheStreamHolds()
    {
        byte[] clx = new byte[21];
        clx[0] = 2;
        BinaryPrimitives.WriteInt32LittleEndian(clx.AsSpan(1), 16);
        BinaryPrimitives.WriteInt32LittleEndian(clx.AsSpan(9), int.MaxValue);
        byte[] stream = Encoding.Unicode.GetBytes("text");

        Ww8PieceTable pieces = Ww8PieceTable.Parse(clx, stream, Encoding.Latin1, []);

        long before = GC.GetAllocatedBytesForCurrentThread();
        pieces.ReadText(0, int.MaxValue).ShouldBe("text");
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(100_000);
    }
}
