using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using XRay.Office.Core.Threading;

namespace XRay.Office.Rendering.Images;

/// <summary>
/// Reads a baseline TIFF's first image, which Skia has no codec for.
/// </summary>
/// <remarks>
/// <para>
/// Black and white, grey, palette, RGB and CMYK, in strips or tiles, samples interleaved or in
/// planes, of one, two, four, eight or sixteen bits, stored plainly or with PackBits, LZW or
/// deflate and the horizontal predictor. That is what an office document holds: Office itself writes
/// uncompressed and LZW RGB. Fax and JPEG compression, YCbCr, CIE colour and floating-point samples
/// are not read, and neither is BigTIFF; the picture is then left out, as it was before.
/// </para>
/// <para>
/// <strong>Nothing the file says is believed.</strong> Offsets and counts are checked against the
/// bytes there are, a strip that is short or damaged leaves the rest of itself empty, and the size
/// of the image is refused when the file is too small to hold it at the best its compression can do,
/// so a short file cannot ask for a large buffer.
/// </para>
/// </remarks>
internal static class TiffDecoder
{
    /// <summary>A decoded image: straight-alpha RGBA, eight bits a channel.</summary>
    internal readonly record struct Decoded(int Width, int Height, byte[] Pixels);

    private const int MaxDimension = 1 << 16;

    /// <summary>Whether the bytes begin as a TIFF in either byte order.</summary>
    public static bool IsTiff(ReadOnlySpan<byte> data)
        => data.Length >= 8
           && (data[..4].SequenceEqual((ReadOnlySpan<byte>)[(byte)'I', (byte)'I', 42, 0])
               || data[..4].SequenceEqual((ReadOnlySpan<byte>)[(byte)'M', (byte)'M', 0, 42]));

    /// <summary>
    /// The first image, or null when it is damaged, of a kind this does not read, or larger than
    /// <paramref name="maxPixels"/>.
    /// </summary>
    /// <param name="data">The file.</param>
    /// <param name="maxPixels">The most pixels to decode; zero for no limit.</param>
    public static Decoded? Decode(ReadOnlyMemory<byte> data, long maxPixels)
    {
        if (!IsTiff(data.Span) || Header.Read(data.Span) is not { } header) return null;
        if (maxPixels > 0 && (long)header.Width * header.Height > maxPixels) return null;

        bool turned = header.Orientation >= 5;
        int width = turned ? header.Height : header.Width;
        int height = turned ? header.Width : header.Height;
        byte[] pixels = new byte[checked(width * height * 4)];

        int planes = header.IsPlanar ? header.Samples : 1;
        int across = (header.Width + header.BlockWidth - 1) / header.BlockWidth;
        int down = (header.Height + header.BlockHeight - 1) / header.BlockHeight;
        int samplesPerRow = header.BlockWidth * (header.IsPlanar ? 1 : header.Samples);
        int rowBytes = checked((int)((((long)samplesPerRow * header.Bits) + 7) / 8));

        // A block's planes are decoded together, because a pixel's colour needs all of them.
        byte[][] blocks = new byte[planes][];
        for (int plane = 0; plane < planes; plane++) blocks[plane] = new byte[checked(rowBytes * header.BlockHeight)];

        Span<int> samples = stackalloc int[MaxSamples];

        for (int blockY = 0; blockY < down; blockY++)
        {
            int top = blockY * header.BlockHeight;
            int rows = Math.Min(header.BlockHeight, header.Height - top);

            for (int blockX = 0; blockX < across; blockX++)
            {
                OfficeOperation.ThrowIfCancelled();

                int read = rows;
                for (int plane = 0; plane < planes; plane++)
                {
                    // A last strip may hold only the rows there are; a tile is always whole.
                    int wanted = rowBytes * (header.IsTiled ? header.BlockHeight : rows);
                    int got = Expand(data, header, (((long)plane * down) + blockY) * across + blockX,
                        blocks[plane].AsSpan(0, wanted));
                    read = Math.Min(read, got / rowBytes);

                    if (header.Predictor == 2) Undo(blocks[plane].AsSpan(0, got), rowBytes, header, planes > 1 ? 1 : header.Samples);
                }

                int left = blockX * header.BlockWidth;
                int columns = Math.Min(header.BlockWidth, header.Width - left);

                for (int row = 0; row < read; row++)
                {
                    for (int column = 0; column < columns; column++)
                    {
                        for (int sample = 0; sample < header.Samples; sample++)
                        {
                            samples[sample] = header.IsPlanar
                                ? Sample(blocks[sample], row * rowBytes, column, header)
                                : Sample(blocks[0], row * rowBytes, (column * header.Samples) + sample, header);
                        }

                        (int x, int y) = Placed(left + column, top + row, header);
                        header.Write(samples, pixels.AsSpan(((y * width) + x) * 4, 4));
                    }
                }
            }
        }

        return new Decoded(width, height, pixels);
    }

    /// <summary>The most samples a pixel may have: CMYK, an alpha and three nobody needs.</summary>
    private const int MaxSamples = 8;

    /// <summary>Where a stored pixel goes, for the eight orientations.</summary>
    private static (int X, int Y) Placed(int x, int y, Header header)
    {
        int right = header.Width - 1 - x;
        int bottom = header.Height - 1 - y;

        return header.Orientation switch
        {
            2 => (right, y),
            3 => (right, bottom),
            4 => (x, bottom),
            5 => (y, x),
            6 => (bottom, x),
            7 => (bottom, right),
            8 => (y, right),
            _ => (x, y),
        };
    }

    /// <summary>One sample at its own depth, except that sixteen bits come back as the upper eight.</summary>
    private static int Sample(byte[] block, int rowStart, int index, Header header)
    {
        switch (header.Bits)
        {
            case 8:
                return block[rowStart + index];

            case 16:
                return block[rowStart + (index * 2) + (header.IsBigEndian ? 0 : 1)];

            default:
                int bit = index * header.Bits;
                return (block[rowStart + (bit >> 3)] >> (8 - header.Bits - (bit & 7))) & ((1 << header.Bits) - 1);
        }
    }

    /// <summary>Undoes the horizontal predictor, which stores each sample less the one before it.</summary>
    private static void Undo(Span<byte> block, int rowBytes, Header header, int stride)
    {
        for (int start = 0; start + rowBytes <= block.Length; start += rowBytes)
        {
            Span<byte> row = block.Slice(start, rowBytes);

            if (header.Bits == 8)
            {
                for (int i = stride; i < row.Length; i++) row[i] += row[i - stride];
                continue;
            }

            for (int i = stride * 2; i + 1 < row.Length; i += 2)
            {
                Span<byte> at = row[i..];
                ReadOnlySpan<byte> before = row[(i - (stride * 2))..];
                if (header.IsBigEndian)
                {
                    BinaryPrimitives.WriteUInt16BigEndian(at, unchecked((ushort)(
                        BinaryPrimitives.ReadUInt16BigEndian(at) + BinaryPrimitives.ReadUInt16BigEndian(before))));
                }
                else
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(at, unchecked((ushort)(
                        BinaryPrimitives.ReadUInt16LittleEndian(at) + BinaryPrimitives.ReadUInt16LittleEndian(before))));
                }
            }
        }
    }

    /// <summary>Decompresses one strip or tile, and answers how many bytes of it there were.</summary>
    private static int Expand(ReadOnlyMemory<byte> data, Header header, long index, Span<byte> into)
    {
        if (index >= header.Offsets.Length) return 0;

        long offset = header.Offsets[index];
        if (offset >= data.Length) return 0;

        // A count is optional for one plain strip, and a wrong one is no reason to lose the picture.
        long count = index < header.Counts.Length && header.Counts[index] > 0
            ? header.Counts[index]
            : data.Length - offset;
        // No compression here makes its data twice as long. Without this, every tile of a file whose
        // tiles all claim the whole of it, and hold codes that write nothing, would read all of it.
        count = Math.Min(count, (into.Length * 2L) + 1024);
        ReadOnlyMemory<byte> stored = data.Slice((int)offset, (int)Math.Min(count, data.Length - offset));

        switch (header.Compression)
        {
            case PackBits:
                return ExpandPackBits(stored.Span, into);
            case Lzw:
                return ExpandLzw(stored.Span, into);
            case Deflate or OldDeflate:
                return Inflate(stored, into);
            default:
                int length = Math.Min(stored.Length, into.Length);
                stored.Span[..length].CopyTo(into);
                return length;
        }
    }

    private static int ExpandPackBits(ReadOnlySpan<byte> stored, Span<byte> into)
    {
        int from = 0, to = 0;

        while (from < stored.Length && to < into.Length)
        {
            sbyte control = unchecked((sbyte)stored[from++]);

            if (control >= 0)
            {
                int length = Math.Min(control + 1, Math.Min(stored.Length - from, into.Length - to));
                stored.Slice(from, length).CopyTo(into[to..]);
                from += length;
                to += length;
            }
            else if (control != sbyte.MinValue)
            {
                if (from >= stored.Length) break;

                int length = Math.Min(1 - control, into.Length - to);
                into.Slice(to, length).Fill(stored[from++]);
                to += length;
            }
        }

        return to;
    }

    /// <summary>
    /// TIFF's LZW: codes of nine to twelve bits, the first bit highest, each width given up one
    /// code early.
    /// </summary>
    private static int ExpandLzw(ReadOnlySpan<byte> stored, Span<byte> into)
    {
        const int Clear = 256, End = 257, First = 258, Full = 4096;

        // An entry is an earlier entry and one byte more. Its string is found in what has been
        // written already, at the place the entry was made, so it is copied and never rebuilt.
        int[] starts = new int[Full];
        int[] lengths = new int[Full];

        int to = 0, next = First, width = 9, previous = -1, previousStart = 0, previousLength = 0;
        int bits = 0, held = 0;

        foreach (byte value in stored)
        {
            bits = (bits << 8) | value;
            held += 8;
            if (held < width) continue;

            int code = (bits >> (held - width)) & ((1 << width) - 1);
            held -= width;
            bits &= (1 << held) - 1;

            if (code == End) break;

            if (code == Clear)
            {
                next = First;
                width = 9;
                previous = -1;
                continue;
            }

            int start = to, length;
            if (code < Clear)
            {
                if (to >= into.Length) break;
                into[to++] = (byte)code;
                length = 1;
            }
            else if (code < next)
            {
                length = Copy(into, starts[code], lengths[code], ref to);
            }
            else if (code == next && previous >= 0)
            {
                // The one code that may be used before it is made: the last string and its own
                // first byte again.
                length = Copy(into, previousStart, previousLength + 1, ref to);
            }
            else
            {
                break;
            }

            if (previous >= 0 && next < Full)
            {
                starts[next] = previousStart;
                lengths[next] = previousLength + 1;
                next++;
            }

            if (to >= into.Length) break;

            previous = code;
            previousStart = start;
            previousLength = length;

            // One early: the encoder widens before the last code of a width is used.
            width = next switch { >= 2047 => 12, >= 1023 => 11, >= 511 => 10, _ => 9 };
        }

        return to;

        static int Copy(Span<byte> into, int start, int length, ref int to)
        {
            int copied = Math.Min(length, into.Length - to);

            // Byte by byte, because the last string may run into the one being written.
            for (int i = 0; i < copied; i++) into[to + i] = into[start + i];
            to += copied;
            return copied;
        }
    }

    private static int Inflate(ReadOnlyMemory<byte> stored, Span<byte> into)
    {
        int to = 0;

        try
        {
            // Not a copy when it can be helped: every tile may claim the whole file.
            using MemoryStream source = MemoryMarshal.TryGetArray(stored, out ArraySegment<byte> array)
                ? new(array.Array!, array.Offset, array.Count, writable: false)
                : new(stored.ToArray(), writable: false);
            using ZLibStream inflated = new(source, CompressionMode.Decompress);

            while (to < into.Length && inflated.Read(into[to..]) is > 0 and int read) to += read;
        }
        catch (InvalidDataException)
        {
            // What came out before the damage is still the picture.
        }

        return to;
    }

    private const int Uncompressed = 1;
    private const int Lzw = 5;
    private const int Deflate = 8;
    private const int OldDeflate = 32946;
    private const int PackBits = 32773;

    /// <summary>What the first directory says, checked.</summary>
    private sealed class Header
    {
        private const int WhiteIsZero = 0, BlackIsZero = 1, Rgb = 2, Palette = 3, Separated = 5;

        public int Width { get; private init; }

        public int Height { get; private init; }

        public int Bits { get; private init; }

        public int Samples { get; private init; }

        public int Compression { get; private init; }

        public int Predictor { get; private init; }

        public int Orientation { get; private init; }

        public bool IsBigEndian { get; private init; }

        public bool IsPlanar { get; private init; }

        public bool IsTiled { get; private init; }

        public int BlockWidth { get; private init; }

        public int BlockHeight { get; private init; }

        public uint[] Offsets { get; private init; } = [];

        public uint[] Counts { get; private init; } = [];

        private int Photometric { get; init; }

        private int Colours { get; init; }

        /// <summary>Which sample is the alpha, or -1; and whether the colours are multiplied by it.</summary>
        private int Alpha { get; init; }

        private bool IsAssociated { get; init; }

        private byte[] Map { get; init; } = [];

        public static Header? Read(ReadOnlySpan<byte> data)
        {
            Directory entries = new(data);

            long width = entries.Value(256, 0);
            long height = entries.Value(257, 0);
            if (width is <= 0 or > MaxDimension || height is <= 0 or > MaxDimension) return null;

            int samples = (int)Math.Min(entries.Value(277, 1), int.MaxValue);
            uint[] depths = entries.Values(258);
            int bits = depths.Length == 0 ? 1 : (int)Math.Min(depths[0], int.MaxValue);
            if (samples is < 1 or > MaxSamples || bits is not (1 or 2 or 4 or 8 or 16)) return null;
            if (depths.Any(depth => depth != bits)) return null;

            // Unsigned whole numbers are the only samples read, and undefined ones are taken for them.
            if (entries.Values(339).Any(format => format is not (1 or 4))) return null;

            // The other bit order within a byte belongs to fax data.
            if (entries.Value(266, 1) != 1) return null;

            int compression = (int)Math.Min(entries.Value(259, 1), int.MaxValue);
            int photometric = (int)Math.Min(entries.Value(262, uint.MaxValue), int.MaxValue);
            int colours = photometric switch
            {
                WhiteIsZero or BlackIsZero or Palette => 1,
                Rgb => 3,
                Separated => 4,
                _ => int.MaxValue,
            };
            if (samples < colours) return null;

            // An ink set other than CMYK has inks nobody has named.
            if (photometric == Separated && entries.Value(332, 1) != 1) return null;

            int predictor = (int)Math.Min(entries.Value(317, 1), int.MaxValue);
            if (predictor is not (1 or 2) || (predictor == 2 && bits < 8)) return null;

            // libtiff takes an extra sample that says nothing of itself for a multiplied alpha when
            // it follows three colours, because so many writers forgot to say.
            uint[] extra = entries.Values(338);
            int alpha = samples > colours && (extra is [1 or 2, ..] || colours == 3) ? colours : -1;

            bool tiled = entries.Values(324).Length > 0;
            long blockWidth = tiled ? entries.Value(322, 0) : width;
            long blockHeight = tiled ? entries.Value(323, 0) : Math.Min(entries.Value(278, uint.MaxValue), height);
            if (blockWidth is <= 0 or > MaxDimension || blockHeight is <= 0 or > MaxDimension) return null;

            // Both sides of a tile are multiples of sixteen, without which an image could be a tile a pixel.
            if (tiled && (blockWidth % 16 != 0 || blockHeight % 16 != 0)) return null;

            long expansion = compression switch
            {
                // A truncated file still has a picture in it, down to half of one.
                Uncompressed => 2,
                PackBits => 64,

                // The longest string twelve bits can name, four thousand bytes, from a byte and a half.
                Lzw => 2731,
                Deflate or OldDeflate => 1032,
                _ => 0,
            };
            long size = ((width * samples * bits) + 7) / 8 * height;
            long block = ((blockWidth * samples * bits) + 7) / 8 * blockHeight;
            if (Math.Max(size, block) > data.Length * expansion || width * height * 4 > Array.MaxLength) return null;

            return new Header
            {
                Width = (int)width,
                Height = (int)height,
                Bits = bits,
                Samples = samples,
                Compression = compression,
                Predictor = predictor,
                Orientation = entries.Value(274, 1) is >= 1 and <= 8 and uint orientation ? (int)orientation : 1,
                IsBigEndian = entries.IsBigEndian,
                IsPlanar = samples > 1 && entries.Value(284, 1) == 2,
                IsTiled = tiled,
                BlockWidth = (int)blockWidth,
                BlockHeight = (int)blockHeight,
                Offsets = entries.Values(tiled ? 324 : 273),
                Counts = entries.Values(tiled ? 325 : 279),
                Photometric = photometric,
                Colours = colours,
                Alpha = alpha,
                IsAssociated = alpha >= 0 && extra is not [2, ..],
                Map = photometric == Palette ? ReadMap(entries.Values(320), 1 << Math.Min(bits, 8)) : [],
            };
        }

        /// <summary>The colour map, as red, green and blue for each entry.</summary>
        private static byte[] ReadMap(uint[] stated, int entries)
        {
            byte[] map = new byte[256 * 3];
            int each = stated.Length / 3;

            // Sixteen bits a colour, but for the writers that stored eight.
            int shift = stated.Any(value => value > 255) ? 8 : 0;

            for (int i = 0; i < Math.Min(each, entries); i++)
            {
                map[i * 3] = (byte)(stated[i] >> shift);
                map[(i * 3) + 1] = (byte)(stated[each + i] >> shift);
                map[(i * 3) + 2] = (byte)(stated[(each * 2) + i] >> shift);
            }

            return map;
        }

        /// <summary>Writes one pixel's samples as straight RGBA.</summary>
        public void Write(ReadOnlySpan<int> samples, Span<byte> pixel)
        {
            int red, green, blue;

            switch (Photometric)
            {
                case Palette:
                    ReadOnlySpan<byte> entry = Map.AsSpan(samples[0] * 3, 3);
                    (red, green, blue) = (entry[0], entry[1], entry[2]);
                    break;

                case Rgb:
                    (red, green, blue) = (Eight(samples[0]), Eight(samples[1]), Eight(samples[2]));
                    break;

                case Separated:
                    int black = 255 - Eight(samples[3]);
                    red = (255 - Eight(samples[0])) * black / 255;
                    green = (255 - Eight(samples[1])) * black / 255;
                    blue = (255 - Eight(samples[2])) * black / 255;
                    break;

                default:
                    red = Photometric == WhiteIsZero ? 255 - Eight(samples[0]) : Eight(samples[0]);
                    green = blue = red;
                    break;
            }

            int alpha = Alpha >= 0 ? Eight(samples[Alpha]) : 255;
            if (IsAssociated && alpha is > 0 and < 255)
            {
                red = Math.Min(255, ((red * 255) + (alpha / 2)) / alpha);
                green = Math.Min(255, ((green * 255) + (alpha / 2)) / alpha);
                blue = Math.Min(255, ((blue * 255) + (alpha / 2)) / alpha);
            }

            pixel[0] = (byte)red;
            pixel[1] = (byte)green;
            pixel[2] = (byte)blue;
            pixel[3] = (byte)alpha;
        }

        private int Eight(int sample) => Bits < 8 ? sample * 255 / ((1 << Bits) - 1) : sample;
    }

    /// <summary>The first directory's entries.</summary>
    private readonly ref struct Directory
    {
        private readonly ReadOnlySpan<byte> _data;
        private readonly ReadOnlySpan<byte> _entries;

        public Directory(ReadOnlySpan<byte> data)
        {
            _data = data;
            IsBigEndian = data[0] == 'M';

            uint at = Read32(data[4..]);
            if (at > data.Length - 2) return;

            int count = Read16(data[(int)at..]);
            ReadOnlySpan<byte> entries = data[((int)at + 2)..];
            _entries = entries[..(Math.Min(count, entries.Length / 12) * 12)];
        }

        public bool IsBigEndian { get; }

        /// <summary>A tag's first value, or <paramref name="fallback"/> when it has none.</summary>
        public uint Value(int tag, uint fallback) => Values(tag, 1) is [uint first, ..] ? first : fallback;

        /// <summary>A tag's whole-number values, as many as the file really has.</summary>
        public uint[] Values(int tag, int most = int.MaxValue)
        {
            for (int at = 0; at < _entries.Length; at += 12)
            {
                ReadOnlySpan<byte> entry = _entries.Slice(at, 12);
                if (Read16(entry) != tag) continue;

                int size = Read16(entry[2..]) switch { 1 or 7 => 1, 3 => 2, 4 => 4, _ => 0 };
                if (size == 0) return [];

                long count = Read32(entry[4..]);
                ReadOnlySpan<byte> values = entry[8..];
                if (count * size > 4)
                {
                    uint offset = Read32(values);
                    values = offset < _data.Length ? _data[(int)offset..] : [];
                }

                uint[] read = new uint[(int)Math.Min(Math.Min(count, most), values.Length / size)];
                for (int i = 0; i < read.Length; i++)
                {
                    ReadOnlySpan<byte> value = values[(i * size)..];
                    read[i] = size switch { 1 => value[0], 2 => Read16(value), _ => Read32(value) };
                }

                return read;
            }

            return [];
        }

        private ushort Read16(ReadOnlySpan<byte> at)
            => IsBigEndian ? BinaryPrimitives.ReadUInt16BigEndian(at) : BinaryPrimitives.ReadUInt16LittleEndian(at);

        private uint Read32(ReadOnlySpan<byte> at)
            => IsBigEndian ? BinaryPrimitives.ReadUInt32BigEndian(at) : BinaryPrimitives.ReadUInt32LittleEndian(at);
    }
}
