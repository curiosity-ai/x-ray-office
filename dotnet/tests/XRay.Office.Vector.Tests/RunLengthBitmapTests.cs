using System.Buffers.Binary;
using XRay.Office.Vector.Metafiles;
using Shouldly;

namespace XRay.Office.Vector.Tests;

/// <summary>
/// A run-length DIB's codes can skip pixels, and those show palette entry 0.
/// </summary>
/// <remarks>
/// LibreOffice clears the bitmap to that entry before it decodes (15ae209d28b, in 26.8.4). Measured on a
/// WMF holding an RLE8 bitmap with a jump, a short row and rows after its end: 26.8.4.1 paints all three
/// in entry 0. Left to the rasteriser's decoder they came out transparent.
/// </remarks>
public class RunLengthBitmapTests
{
    /// <summary>A bitmap of three colours, as a DIB of the given compression.</summary>
    private static byte[] Dib(int width, int height, bool fourBit, params byte[] codes)
    {
        byte[] dib = new byte[40 + (3 * 4) + codes.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, 40);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4), width);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), height);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(14), (ushort)(fourBit ? 4 : 8));
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(16), fourBit ? 2u : 1u);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(20), (uint)codes.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(32), 3);
        codes.CopyTo(dib.AsSpan(52));
        return dib;
    }

    /// <summary>The palette indices of the bitmap the DIB became, bottom row first.</summary>
    private static string[] Rows(byte[] dib)
    {
        DeviceIndependentBitmap.Result result = DeviceIndependentBitmap.Read(dib).ShouldNotBeNull();
        result.Length.ShouldBe(dib.Length);

        ReadOnlySpan<byte> bmp = result.Image.EncodedBytes.Span;
        BinaryPrimitives.ReadUInt16LittleEndian(bmp[28..]).ShouldBe((ushort)8);
        BinaryPrimitives.ReadUInt32LittleEndian(bmp[30..]).ShouldBe(0u);

        int start = (int)BinaryPrimitives.ReadUInt32LittleEndian(bmp[10..]);
        int stride = (result.Width + 3) / 4 * 4;
        string[] rows = new string[result.Height];

        for (int y = 0; y < rows.Length; y++)
        {
            rows[y] = string.Concat(bmp.Slice(start + (y * stride), result.Width).ToArray());
        }

        return rows;
    }

    [Fact]
    public void SkippedPixelsTakeTheFirstPaletteEntry()
        => Rows(Dib(6, 4, fourBit: false,
                2, 1, 0, 2, 2, 0, 2, 2, 0, 0,   // two of 1, a jump over two, two of 2
                3, 2, 0, 0,                     // a row that ends early
                0, 3, 1, 2, 1, 0, 0, 1))        // a literal stretch, padded, and the end
            .ShouldBe(["110022", "222000", "121000", "000000"]);

    [Fact]
    public void AFourBitCodeHoldsTwoPixels()
        => Rows(Dib(5, 2, fourBit: true,
                3, 0x12, 0, 0,
                0, 5, 0x12, 0x12, 0x10, 0, 0, 1))
            .ShouldBe(["12100", "12121"]);

    [Fact]
    public void CodesThatRunPastTheRowTheBitmapOrTheDataAreContained()
    {
        Rows(Dib(3, 1, fourBit: false, 200, 1, 0, 0, 200, 2)).ShouldBe(["111"]);
        Rows(Dib(3, 2, fourBit: false, 0, 2, 250, 250, 4, 1)).ShouldBe(["000", "000"]);
        Rows(Dib(3, 1, fourBit: false, 0, 9, 1)).ShouldBe(["100"]);
        Rows(Dib(3, 1, fourBit: false, 3, 5)).ShouldBe(["222"]);
    }
}
