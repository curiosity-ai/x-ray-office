using System.Buffers.Binary;
using System.Text;
using XRay.Office.Core.Documents;
using XRay.Office.WordProcessing.Layout;
using XRay.Office.WordProcessing.Ww8;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A Word 97 DOC built in memory from paragraphs and their sprms, for tests that need one rule of the
/// binary format in isolation.
/// </summary>
/// <remarks>
/// One piece of UTF-16 text, one formatting page per paragraph and per run, no stylesheet: everything a
/// test states is what it wrote, and everything else is Word's default. The streams are padded past the
/// compound file's mini-stream limit, which is what keeps the container writer to a page of code.
/// </remarks>
internal sealed class MiniDoc
{
    private const int TextAt = 0x800;
    private const int PairCount = 0x5D;

    private readonly StringBuilder _text = new();
    private readonly List<(int Start, int End, byte[] Papx)> _paragraphs = [];
    private readonly List<(int Start, int End, byte[] Chpx)> _runs = [];
    private readonly Dictionary<Ww8FibTable, byte[]> _tables = [];

    /// <summary>The <c>Data</c> stream, or null for none.</summary>
    public byte[]? Data { get; set; }

    /// <summary><c>nProduct</c>. Word 2003 unless a test says otherwise.</summary>
    public ushort Product { get; set; } = 0x6000;

    /// <summary>The page sprms of the one section.</summary>
    public byte[] Section { get; set; } = [];

    /// <summary>How many characters there are so far, which is the next one's position.</summary>
    public int Length => _text.Length;

    /// <summary>One sprm: its id, little-endian, then its operand.</summary>
    public static byte[] Sprm(ushort id, params byte[] operand) => [(byte)id, (byte)(id >> 8), .. operand];

    /// <summary>One sprm with a two-byte operand.</summary>
    public static byte[] Sprm16(ushort id, int value) => Sprm(id, (byte)value, (byte)(value >> 8));

    /// <summary>One sprm with a four-byte operand.</summary>
    public static byte[] Sprm32(ushort id, uint value)
        => Sprm(id, (byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24));

    /// <summary>Adds a paragraph, ended by a paragraph mark or by a cell's 0x07.</summary>
    public MiniDoc Paragraph(string text, byte[]? papx = null, byte[]? chpx = null, char end = '\r', byte[]? mark = null)
    {
        int start = _text.Length;
        _text.Append(text).Append(end);
        _paragraphs.Add((start, _text.Length, papx ?? []));
        int textEnd = mark is null ? _text.Length : _text.Length - 1;
        if (chpx is not null) _runs.Add((start, textEnd, chpx));
        if (mark is not null) _runs.Add((textEnd, _text.Length, mark));
        return this;
    }

    /// <summary>States one of the FIB's tables outright.</summary>
    public MiniDoc Table(Ww8FibTable table, byte[] content)
    {
        _tables[table] = content;
        return this;
    }

    /// <summary>Builds the document and lays it out.</summary>
    public WordProcessingPages Layout()
    {
        using MemoryStream file = Build();
        using DocumentSource source = DocumentSource.FromStream(file, "mini.doc");
        using IDocument document = new WordProcessingReader().Read(source);
        return (WordProcessingPages)((IPaginatedDocument)document).Layout();
    }

    /// <summary>Builds the compound file.</summary>
    public MemoryStream Build()
    {
        using MemoryStream main = new();
        main.SetLength(TextAt);
        main.Position = TextAt;
        main.Write(Encoding.Unicode.GetBytes(_text.ToString()));

        Dictionary<Ww8FibTable, byte[]> tables = new(_tables)
        {
            [Ww8FibTable.PieceTable] = Pieces(),
            [Ww8FibTable.ParagraphFormattingIndex] = Pages(main, _paragraphs, isParagraphs: true),
            [Ww8FibTable.SectionDescriptors] = Sections(main),
        };
        if (_runs.Count > 0) tables[Ww8FibTable.CharacterFormattingIndex] = Pages(main, _runs, isParagraphs: false);

        byte[] fib = new byte[TextAt];
        Span<byte> at = fib;
        BinaryPrimitives.WriteUInt16LittleEndian(at, 0xA5EC);
        BinaryPrimitives.WriteUInt16LittleEndian(at[2..], 0x00C1);
        BinaryPrimitives.WriteUInt16LittleEndian(at[4..], Product);
        BinaryPrimitives.WriteUInt16LittleEndian(at[6..], 0x0409);
        BinaryPrimitives.WriteUInt16LittleEndian(at[0x0A..], 0x1200);
        BinaryPrimitives.WriteUInt16LittleEndian(at[0x20..], 14);
        BinaryPrimitives.WriteUInt16LittleEndian(at[0x3E..], 22);
        BinaryPrimitives.WriteInt32LittleEndian(at[0x4C..], _text.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(at[0x98..], PairCount);

        using MemoryStream table = new();
        table.WriteByte(0);
        foreach ((Ww8FibTable index, byte[] content) in tables)
        {
            BinaryPrimitives.WriteInt32LittleEndian(at[(0x9A + (8 * (int)index))..], (int)table.Position);
            BinaryPrimitives.WriteInt32LittleEndian(at[(0x9E + (8 * (int)index))..], content.Length);
            table.Write(content);
        }

        main.Position = 0;
        main.Write(fib);

        List<(string Name, byte[] Content)> streams =
            [("WordDocument", main.ToArray()), ("1Table", table.ToArray())];
        if (Data is not null) streams.Add(("Data", Data));
        return Container(streams);
    }

    private byte[] Pieces()
    {
        byte[] clx = new byte[21];
        clx[0] = 2;
        BinaryPrimitives.WriteInt32LittleEndian(clx.AsSpan(1), 16);
        BinaryPrimitives.WriteInt32LittleEndian(clx.AsSpan(9), _text.Length);
        BinaryPrimitives.WriteInt32LittleEndian(clx.AsSpan(15), TextAt);
        return clx;
    }

    private byte[] Sections(MemoryStream main)
    {
        main.Position = main.Length;
        int at = (int)main.Position;
        main.Write([(byte)Section.Length, (byte)(Section.Length >> 8), .. Section]);

        byte[] plcf = new byte[8 + 12];
        BinaryPrimitives.WriteInt32LittleEndian(plcf.AsSpan(4), _text.Length);
        BinaryPrimitives.WriteInt32LittleEndian(plcf.AsSpan(10), at);
        return plcf;
    }

    private static byte[] Pages(
        MemoryStream main, List<(int Start, int End, byte[] Sprms)> stated, bool isParagraphs)
    {
        byte[] index = new byte[(4 * (stated.Count + 1)) + (4 * stated.Count)];

        for (int i = 0; i < stated.Count; i++)
        {
            (int start, int end, byte[] sprms) = stated[i];
            int from = TextAt + (2 * start);
            int to = TextAt + (2 * end);

            byte[] page = new byte[512];
            BinaryPrimitives.WriteInt32LittleEndian(page, from);
            BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(4), to);
            page[8] = 32;
            page[511] = 1;

            if (isParagraphs)
            {
                // The style index, then the sprms, padded to an even length: the second of the two forms.
                byte[] papx = [0, 0, .. sprms, .. sprms.Length % 2 == 0 ? (byte[])[] : [0]];
                page[65] = (byte)(papx.Length / 2);
                papx.CopyTo(page, 66);
            }
            else
            {
                page[64] = (byte)sprms.Length;
                sprms.CopyTo(page, 65);
            }

            main.SetLength((main.Length + 511) / 512 * 512);
            main.Position = main.Length;
            BinaryPrimitives.WriteInt32LittleEndian(
                index.AsSpan((4 * (stated.Count + 1)) + (4 * i)), (int)(main.Position / 512));
            main.Write(page);

            BinaryPrimitives.WriteInt32LittleEndian(index.AsSpan(4 * i), from);
            BinaryPrimitives.WriteInt32LittleEndian(index.AsSpan(4 * (i + 1)), to);
        }

        return index;
    }

    private static MemoryStream Container(List<(string Name, byte[] Content)> streams)
    {
        const int Sector = 512;
        const uint End = 0xFFFFFFFE;

        int[] sizes = [.. streams.Select(stream => Math.Max(4096, stream.Content.Length))];
        int[] sectors = [.. sizes.Select(size => (size + Sector - 1) / Sector)];

        // Sector 0 is the directory, then the streams, then as many allocation sectors as they all need.
        int used = 1 + sectors.Sum();
        int allocation = 1;
        while (allocation * (Sector / 4) < used + allocation) allocation++;

        uint[] next = [.. Enumerable.Repeat(0xFFFFFFFFu, allocation * (Sector / 4))];
        next[0] = End;

        byte[] directory = new byte[Sector];
        Entry(directory, 0, "Root Entry", type: 5, child: 1, right: -1, start: End, size: 0);

        MemoryStream file = new();
        file.SetLength((long)(1 + used + allocation) * Sector);

        int sector = 1;
        for (int i = 0; i < streams.Count; i++)
        {
            Entry(directory, i + 1, streams[i].Name, type: 2, child: -1,
                right: i + 1 < streams.Count ? i + 2 : -1, start: (uint)sector, size: sizes[i]);
            file.Position = (long)(1 + sector) * Sector;
            file.Write(streams[i].Content);

            for (int part = 0; part < sectors[i]; part++, sector++)
                next[sector] = part + 1 < sectors[i] ? (uint)(sector + 1) : End;
        }

        byte[] header = new byte[Sector];
        ((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]).CopyTo(header);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(24), 0x3E);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(26), 3);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(28), 0xFFFE);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(30), 9);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(32), 6);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(44), allocation);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(48), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(56), 4096);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(60), End);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(68), End);
        header.AsSpan(76).Fill(0xFF);

        for (int i = 0; i < allocation; i++)
        {
            next[used + i] = 0xFFFFFFFD;
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(76 + (4 * i)), used + i);
        }

        file.Position = 0;
        file.Write(header);
        file.Write(directory);
        file.Position = (long)(1 + used) * Sector;
        foreach (uint value in next) file.Write(BitConverter.GetBytes(value));

        file.Position = 0;
        return file;

        static void Entry(byte[] directory, int index, string name, byte type, int child, int right, uint start, int size)
        {
            Span<byte> entry = directory.AsSpan(128 * index, 128);
            Encoding.Unicode.GetBytes(name).CopyTo(entry);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[64..], (ushort)(2 * (name.Length + 1)));
            entry[66] = type;
            entry[67] = 1;
            BinaryPrimitives.WriteInt32LittleEndian(entry[68..], -1);
            BinaryPrimitives.WriteInt32LittleEndian(entry[72..], right);
            BinaryPrimitives.WriteInt32LittleEndian(entry[76..], child);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[116..], start);
            BinaryPrimitives.WriteInt32LittleEndian(entry[120..], size);
        }
    }
}
