using System.Buffers.Binary;
using XRay.Office.Core;
using XRay.Office.Core.Diagnostics;
using XRay.Office.WordProcessing.Ww8;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A damaged File Information Block is refused by the package's own exception and by no other.
/// </summary>
/// <remarks>
/// The block's three counts say how long its arrays are, so a damaged one sends the reader past the end
/// of the stream. LibreOffice's own test corpus holds about twenty such documents
/// (<c>tdf59896.doc</c>, <c>tdf150197_anlv2ListFormat.doc</c>); most are Word 6 and 95 files, whose bytes
/// at those offsets are not counts at all and whose version has to be looked at first.
/// </remarks>
public sealed class Ww8FibTests
{
    /// <summary>Counts reaching past the end of the stream.</summary>
    [Theory]
    [InlineData(0x20, 0xFFFF)]
    [InlineData(0x20, 600)]
    [InlineData(0x3E, 0xFFFF)]
    public void ACountPastTheEndOfTheStreamIsAMalformedDocument(int at, int count)
    {
        byte[] stream = Header(version: 0x00C1);
        BinaryPrimitives.WriteUInt16LittleEndian(stream.AsSpan(at), (ushort)count);

        Should.Throw<MalformedDocumentException>(() => Ww8Fib.Parse(stream));
    }

    /// <summary>Word 95 is named as what it is, whatever its bytes would mean as counts.</summary>
    [Fact]
    public void AnOlderVersionIsUnsupportedBeforeItsCountsAreRead()
    {
        byte[] stream = Header(version: 104);
        BinaryPrimitives.WriteUInt16LittleEndian(stream.AsSpan(0x20), 0xFFFF);

        Should.Throw<UnsupportedFormatException>(() => Ww8Fib.Parse(stream));
    }

    /// <summary>Every truncation of a block either reads or is refused.</summary>
    [Fact]
    public void NoTruncationEscapesAsAnythingElse()
    {
        byte[] stream = Header(version: 0x00C1);

        for (int length = 0; length <= stream.Length; length++)
        {
            try
            {
                Ww8Fib.Parse(stream.AsSpan(0, length));
            }
            catch (OfficeException)
            {
                // The package's own.
            }
        }
    }

    private static byte[] Header(ushort version)
    {
        byte[] stream = new byte[0x400];
        BinaryPrimitives.WriteUInt16LittleEndian(stream, 0xA5EC);
        BinaryPrimitives.WriteUInt16LittleEndian(stream.AsSpan(2), version);
        BinaryPrimitives.WriteUInt16LittleEndian(stream.AsSpan(0x20), 14);
        BinaryPrimitives.WriteUInt16LittleEndian(stream.AsSpan(0x3E), 22);
        BinaryPrimitives.WriteUInt16LittleEndian(stream.AsSpan(0x98), 0x5D);
        return stream;
    }
}
