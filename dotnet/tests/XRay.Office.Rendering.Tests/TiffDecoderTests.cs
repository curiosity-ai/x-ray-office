using System.Buffers.Binary;
using XRay.Office.Core.Documents;
using XRay.Office.Core.Graphics;
using XRay.Office.Rendering.Images;
using Shouldly;

namespace XRay.Office.Rendering.Tests;

/// <summary>TIFF pictures, which Skia does not read.</summary>
public sealed class TiffDecoderTests
{
    private static RasterImage? Decode(byte[] file) => RasterImageDecoder.Decode(file);

    private static (int R, int G, int B, int A) Pixel(RasterImage image, int x, int y)
    {
        ReadOnlySpan<byte> pixel = image.Pixels.Span.Slice(((y * image.Width) + x) * 4, 4);
        return (pixel[0], pixel[1], pixel[2], pixel[3]);
    }

    public static TheoryData<string, byte[]> Written => new()
    {
        { "lzw", TiffFixtures.Lzw },
        { "lzw and predictor", TiffFixtures.LzwPredicted },
        { "deflate", TiffFixtures.Deflated },
        { "packbits", TiffFixtures.PackedBits },
    };

    [Theory]
    [MemberData(nameof(Written))]
    public void EveryPixelOfALibtiffPictureIsRead(string compression, byte[] file)
    {
        RasterImage image = Decode(file).ShouldNotBeNull(compression);

        (image.Width, image.Height).ShouldBe((40, 24));
        image.EncodedMediaType.ShouldBe("image/tiff");

        for (int y = 0; y < 24; y++)
        {
            for (int x = 0; x < 40; x++)
            {
                Pixel(image, x, y).ShouldBe((x * 6 & 255, y * 10 & 255, x * y & 255, 255), $"{compression} at {x},{y}");
            }
        }
    }

    /// <summary>A LZW stream long enough to fill the table, clear it and start again.</summary>
    [Fact]
    public void ALongLzwStripRunsThroughEveryCodeWidth()
    {
        byte[] noise = new byte[256 * 64];
        new Random(7).NextBytes(noise);

        RasterImage image = Decode(Tiff(256, 64, 8, 1, 1, Lzw(noise), (259, 5))).ShouldNotBeNull();

        for (int i = 0; i < noise.Length; i++) image.Pixels.Span[i * 4].ShouldBe(noise[i]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BlackAndWhiteIsReadInEitherByteOrderAndSense(bool bigEndian)
    {
        // Ten across, so a row is two bytes and six bits of the second are nothing.
        byte[] rows = [0b1000_0000, 0b0100_0000, 0b0000_0001, 0b1000_0000];

        RasterImage white = Decode(Tiff(10, 2, 1, 1, photometric: 0, rows, bigEndian)).ShouldNotBeNull();
        Pixel(white, 0, 0).ShouldBe((0, 0, 0, 255));
        Pixel(white, 1, 0).ShouldBe((255, 255, 255, 255));
        Pixel(white, 9, 0).ShouldBe((0, 0, 0, 255));
        Pixel(white, 7, 1).ShouldBe((0, 0, 0, 255));

        Pixel(Decode(Tiff(10, 2, 1, 1, photometric: 1, rows, bigEndian))!, 0, 0).ShouldBe((255, 255, 255, 255));
    }

    [Fact]
    public void APalettesColoursAreSixteenBit()
    {
        // Two entries of four bits: red, then a half-bright green.
        int[] map = [.. new int[48]];
        map[0] = 0xFFFF;
        map[16 + 1] = 0x8000;

        RasterImage image = Decode(Tiff(2, 1, 4, 1, 3, [0x01], (320, map))).ShouldNotBeNull();

        Pixel(image, 0, 0).ShouldBe((255, 0, 0, 255));
        Pixel(image, 1, 0).ShouldBe((0, 0x80, 0, 255));
    }

    /// <summary>
    /// Colours multiplied by their alpha come back as they were; those that are not are left alone.
    /// </summary>
    [Theory]
    [InlineData(1, 200)]
    [InlineData(2, 100)]
    [InlineData(0, 200)]
    public void AnAlphaIsTheFourthSample(int kind, int red)
        => Pixel(Decode(Tiff(1, 1, 8, 4, 2, [100, 0, 0, 128], (338, kind)))!, 0, 0).ShouldBe((red is 200 ? 199 : 100, 0, 0, 128));

    [Fact]
    public void InkIsTurnedIntoLight()
        => Pixel(Decode(Tiff(1, 1, 8, 4, 5, [255, 0, 0, 0]))!, 0, 0).ShouldBe((0, 255, 255, 255));

    [Fact]
    public void SixteenBitSamplesKeepTheirUpperHalf()
    {
        Pixel(Decode(Tiff(1, 1, 16, 1, 1, [0x34, 0x12]))!, 0, 0).R.ShouldBe(0x12);
        Pixel(Decode(Tiff(1, 1, 16, 1, 1, [0x12, 0x34], bigEndian: true))!, 0, 0).R.ShouldBe(0x12);
    }

    /// <summary>Three planes, each its own strip.</summary>
    [Fact]
    public void PlanesArePutBackTogether()
        => Pixel(
                Decode(Tiff(2, 1, 8, 3, 2, [1, 2, 3, 4, 5, 6], (284, 2), (273, Longs(8, 10, 12)), (279, Longs(2, 2, 2))))!, 1, 0)
            .ShouldBe((2, 4, 6, 255));

    /// <summary>Two tiles of sixteen for an image of twenty across, the second mostly outside it.</summary>
    [Fact]
    public void TilesAreClippedToTheImage()
    {
        byte[] tiles = new byte[512];
        tiles.AsSpan(0, 256).Fill(10);
        tiles.AsSpan(256).Fill(20);

        RasterImage image = Decode(Tiff(
            20, 2, 8, 1, 1, tiles, (322, 16), (323, 16), (324, Longs(8, 264)), (325, Longs(256, 256)))).ShouldNotBeNull();

        (image.Width, image.Height).ShouldBe((20, 2));
        Pixel(image, 15, 1).R.ShouldBe(10);
        Pixel(image, 16, 1).R.ShouldBe(20);
    }

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(2, 2, 0)]
    [InlineData(3, 2, 1)]
    [InlineData(4, 0, 1)]
    [InlineData(5, 0, 0)]
    [InlineData(6, 1, 0)]
    [InlineData(7, 1, 2)]
    [InlineData(8, 0, 2)]
    public void TheFirstPixelGoesWhereTheOrientationSays(int orientation, int x, int y)
    {
        RasterImage image = Decode(Tiff(3, 2, 8, 1, 1, [9, 1, 1, 1, 1, 1], (274, orientation))).ShouldNotBeNull();

        (image.Width, image.Height).ShouldBe(orientation < 5 ? (3, 2) : (2, 3));
        Pixel(image, x, y).R.ShouldBe(9);
    }

    [Fact]
    public void ATruncatedPictureKeepsWhatIsThere()
    {
        byte[] file = Tiff(4, 4, 8, 1, 1, [7, 7, 7, 7, 7, 7, 7, 7], (279, 16));

        RasterImage image = Decode(file).ShouldNotBeNull();
        Pixel(image, 0, 0).ShouldBe((7, 7, 7, 255));
    }

    /// <summary>A short file cannot ask for a large picture, whatever compression it claims.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(32773)]
    public void ASizeTheFileCannotHoldIsRefusedBeforeItIsAllocated(int compression)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();

        Decode(Tiff(11000, 11000, 8, 4, 2, [1, 2, 3, 4], (259, compression))).ShouldBeNull();

        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(1_000_000);
    }

    [Fact]
    public void TheLimitOnPixelsAppliesToATiffToo()
    {
        RasterImage picture = RasterImage.Encoded(TiffFixtures.Lzw, "image/tiff");

        RasterImageDecoder.Ensure(picture, 900, OversizedImagePolicy.Skip).ShouldBeNull();
        RasterImageDecoder.Ensure(picture, 960, OversizedImagePolicy.Skip).ShouldNotBeNull();
    }

    /// <summary>What a damaged file gives is a picture or nothing, and never an exception.</summary>
    [Fact]
    public void ADamagedFileNeverThrows()
    {
        Random random = new(11);

        foreach (byte[] whole in (byte[][])[TiffFixtures.Lzw, TiffFixtures.LzwPredicted, TiffFixtures.Deflated, TiffFixtures.PackedBits])
        {
            for (int length = 0; length < whole.Length; length += 7) Decode(whole[..length]);

            for (int round = 0; round < 400; round++)
            {
                byte[] damaged = [.. whole];
                for (int i = 0; i < 4; i++) damaged[random.Next(4, damaged.Length)] = (byte)random.Next(256);

                // The directory is a few hundred bytes of the file and all of its danger.
                int directory = BinaryPrimitives.ReadInt32LittleEndian(whole.AsSpan(4));
                damaged[directory + random.Next(Math.Min(180, damaged.Length - directory))] = (byte)random.Next(256);

                Decode(damaged);
            }
        }
    }

    /// <summary>65,536 tiles that each claim the whole file, which holds only codes that write nothing.</summary>
    [Fact]
    public void TilesThatShareOneLongStripAreNotEachReadToItsEnd()
    {
        byte[] clears = new byte[2_250_000];
        for (int bit = 0; bit < clears.Length * 8; bit += 9) clears[bit >> 3] |= (byte)(128 >> (bit & 7));

        byte[] file = Tiff(4096, 4096, 8, 1, 1, clears, (259, 5), (322, 16), (323, 16),
            (324, Longs([.. Enumerable.Repeat(8, 65536)])));

        long started = Environment.TickCount64;
        Decode(file).ShouldNotBeNull();
        (Environment.TickCount64 - started).ShouldBeLessThan(20_000);
    }

    // ------------------------------------------------------------------ writing one

    private static int[] Longs(params int[] values) => values;

    private static byte[] Tiff(
        int width, int height, int bits, int samples, int photometric, byte[] strip, params (int Tag, object Value)[] entries)
        => Tiff(width, height, bits, samples, photometric, strip, false, entries);

    /// <summary>A header, the strip at offset eight, and a directory of long integers after it.</summary>
    private static byte[] Tiff(
        int width, int height, int bits, int samples, int photometric, byte[] strip, bool bigEndian,
        params (int Tag, object Value)[] entries)
    {
        SortedDictionary<int, int[]> tags = new()
        {
            [256] = [width],
            [257] = [height],
            [258] = [.. Enumerable.Repeat(bits, samples)],
            [259] = [1],
            [262] = [photometric],
            [273] = [8],
            [277] = [samples],
            [279] = [strip.Length],
        };
        foreach ((int tag, object value) in entries) tags[tag] = value as int[] ?? [(int)value];

        List<byte> file = [.. bigEndian ? "MM\0*"u8 : "II*\0"u8];
        List<byte> values = [];
        int directory = 8 + strip.Length;
        int after = directory + 2 + (tags.Count * 12) + 4;

        Long(file, directory);
        file.AddRange(strip);
        Short(file, tags.Count);

        foreach ((int tag, int[] stated) in tags)
        {
            Short(file, tag);
            Short(file, 4);
            Long(file, stated.Length);
            if (stated.Length == 1)
            {
                Long(file, stated[0]);
                continue;
            }

            Long(file, after + values.Count);
            foreach (int value in stated) Long(values, value);
        }

        Long(file, 0);
        file.AddRange(values);
        return [.. file];

        void Long(List<byte> into, int value)
        {
            byte[] bytes = new byte[4];
            if (bigEndian) BinaryPrimitives.WriteInt32BigEndian(bytes, value);
            else BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
            into.AddRange(bytes);
        }

        void Short(List<byte> into, int value)
        {
            byte[] bytes = new byte[2];
            if (bigEndian) BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)value);
            else BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)value);
            into.AddRange(bytes);
        }
    }

    /// <summary>TIFF 6.0's own LZW encoder, section 13.</summary>
    private static byte[] Lzw(byte[] data)
    {
        List<byte> output = [];
        Dictionary<(int Prefix, byte Next), int> table = [];
        int next = 258, width = 9, held = 0, count = 0;

        Write(256);
        int prefix = data[0];

        foreach (byte value in data.Skip(1))
        {
            if (table.TryGetValue((prefix, value), out int code))
            {
                prefix = code;
                continue;
            }

            Write(prefix);
            table[(prefix, value)] = next++;
            if (next is 512 or 1024 or 2048) width++;

            if (next == 4095)
            {
                Write(256);
                table.Clear();
                next = 258;
                width = 9;
            }

            prefix = value;
        }

        Write(prefix);
        Write(257);
        if (count > 0) output.Add((byte)(held << (8 - count)));
        return [.. output];

        void Write(int code)
        {
            held = (held << width) | code;
            count += width;
            while (count >= 8)
            {
                count -= 8;
                output.Add((byte)(held >> count));
                held &= (1 << count) - 1;
            }
        }
    }
}
