using XRay.Office.Core.Graphics;
using XRay.Office.Core.Threading;
using XRay.Office.Spreadsheets.Layout;
using XRay.Office.Spreadsheets.Ooxml;

namespace XRay.Office.Spreadsheets.Xlsb;

/// <summary>
/// Reads the sparklines of a binary workbook's worksheets.
/// </summary>
/// <remarks>
/// <para>
/// They state what <c>x14:sparklineGroups</c> does in an <c>.xlsx</c>, as future records
/// ([MS-XLSB] 2.1.7.62): <c>BrtBeginSparklineGroup</c> (2.4.228) holds a group's look and each
/// <c>BrtSparkline</c> (2.4.808) after it a cell and a formula that is one area. They are drawn as an
/// <c>.xlsx</c>'s are.
/// </para>
/// <para>
/// LibreOffice's filter skips these records, so there is no reference output for them and the
/// specification is what this follows.
/// </para>
/// </remarks>
internal static class XlsbSparklines
{
    /// <summary>Whether a worksheet part states any.</summary>
    public static bool IsIn(byte[]? part)
        => part is not null && Biff12Stream.Records(part).Any(record => record.Id == Biff12.Sparkline);

    /// <summary>Gives each sheet the sparklines its part states.</summary>
    /// <param name="file">The workbook.</param>
    /// <param name="sheets">Its sheets, in its own order.</param>
    /// <param name="holding">The positions of the sheets whose parts state any.</param>
    public static void Read(XlsbFile file, IReadOnlyList<SheetLayout> sheets, IReadOnlySet<int> holding)
    {
        XlsxPalette? palette = null;
        Dictionary<int, SheetSparklineSource?> sources = [];

        for (int at = 0; at < sheets.Count; at++)
        {
            if (!holding.Contains(at)) continue;
            if (file.LoadSheet(file.Sheets[at]) is not { } part) continue;

            palette ??= XlsxPalette.Read(null, file.ThemeRoot);
            sheets[at].Sparklines = Read(part, file.References, palette, Source);
        }

        SheetSparklineSource? Source(int sheet)
        {
            if (sheet >= sheets.Count) return null;
            if (sources.TryGetValue(sheet, out SheetSparklineSource? known)) return known;

            SheetGrid grid = sheets[sheet].Grid;
            return sources[sheet] = file.LoadSheet(file.Sheets[sheet]) is { } part
                ? new SheetSparklineSource(
                    ReadValues(part, file.SharedStrings),
                    (row, column) => grid.Rows.IsHidden(row) || grid.Columns.IsHidden(column))
                : null;
        }
    }

    private static Dictionary<(int Row, int Column), SheetSparkline> Read(
        byte[] part, XlsbReferences references, XlsxPalette palette, Func<int, SheetSparklineSource?> source)
    {
        SheetSparklineReader reader = new();
        SheetSparklineGroup? group = null;
        List<SheetSparklineCells> cells = [];

        foreach (Biff12Record record in Biff12Stream.Records(part))
        {
            OfficeOperation.Poll();
            switch (record.Id)
            {
                case Biff12.SparklineGroup:
                    Close();
                    group = ReadGroup(record.Data.Span, palette);
                    break;

                case Biff12.SparklineGroup + 1:
                    Close();
                    break;

                case Biff12.Sparkline when group is not null:
                    if (ReadSparkline(record.Data.Span) is { } one) cells.Add(one);
                    break;
            }
        }

        // A part cut short inside a group still has the sparklines before the cut.
        Close();
        return reader.Sparklines;

        void Close()
        {
            if (group is not null) reader.Add(group, cells);
            group = null;
            cells.Clear();
        }

        SheetSparklineCells? ReadSparkline(ReadOnlySpan<byte> data)
        {
            Biff12Cursor cursor = new(data);
            ReadHeader(ref cursor, out SheetRange? cell, out ReadOnlySpan<byte> formula);
            if (cursor.IsExhausted || cell is not { RowCount: 1, ColumnCount: 1 } at || formula.IsEmpty) return null;
            return references.AreaOf(formula) is { } area && source(area.Sheet) is { } sheet
                ? new SheetSparklineCells(at.FirstRow, at.FirstColumn, sheet, area.Range)
                : null;
        }
    }

    /// <summary>The header every future record begins with ([MS-XLSB] 2.5.61).</summary>
    /// <param name="cursor">The record, left after the header.</param>
    /// <param name="cell">The first range the header lists, which is the cell of a sparkline.</param>
    /// <param name="formula">The tokens of the first formula it lists, or none.</param>
    private static void ReadHeader(ref Biff12Cursor cursor, out SheetRange? cell, out ReadOnlySpan<byte> formula)
    {
        const uint HasReferences = 0x01;
        const uint HasRanges = 0x02;
        const uint HasFormulas = 0x04;
        const uint HasRelationship = 0x08;

        cell = null;
        formula = [];
        uint flags = cursor.ReadUInt32();

        if ((flags & HasReferences) != 0) cursor.ReadBytes(Times(cursor.ReadUInt32(), 4 + 16));

        if ((flags & HasRanges) != 0)
        {
            uint count = cursor.ReadUInt32();
            for (uint at = 0; at < count && !cursor.IsExhausted; at++)
            {
                cursor.Skip(4);
                int ranges = Math.Max(0, cursor.ReadInt32());
                if (at == 0 && ranges > 0)
                {
                    (int firstRow, int lastRow, int firstColumn, int lastColumn) = cursor.ReadRange();
                    SheetRange first = new(firstColumn, firstRow, lastColumn, lastRow);
                    if (first.IsValid && lastRow <= SheetAddress.MaxRow && lastColumn <= SheetAddress.MaxColumn)
                        cell = first;
                    ranges--;
                }

                cursor.ReadBytes(Times((uint)ranges, 16));
            }
        }

        if ((flags & HasFormulas) != 0)
        {
            uint count = cursor.ReadUInt32();
            for (uint at = 0; at < count && !cursor.IsExhausted; at++)
            {
                cursor.Skip(4);
                uint tokens = cursor.ReadUInt32();
                uint extra = cursor.ReadUInt32();
                ReadOnlySpan<byte> body = cursor.ReadBytes(tokens);
                if (at == 0) formula = body;
                cursor.ReadBytes(extra);
            }
        }

        if ((flags & HasRelationship) != 0) cursor.ReadBytes(Times(cursor.ReadUInt32(), 2));

        static uint Times(uint count, uint size) => (uint)Math.Min(uint.MaxValue, (ulong)count * size);
    }

    /// <summary>What a group states, or null when the record is too short to state it.</summary>
    private static SheetSparklineGroup? ReadGroup(ReadOnlySpan<byte> data, XlsxPalette palette)
    {
        Biff12Cursor cursor = new(data);
        ReadHeader(ref cursor, out _, out _);

        int flags = cursor.ReadUInt16();
        Colour series = ReadColour(ref cursor, palette) ?? SheetSparklineReader.DefaultSeries;
        Colour negative = ReadColour(ref cursor, palette) ?? series;
        Colour axis = ReadColour(ref cursor, palette) ?? Colour.Black;
        Colour markers = ReadColour(ref cursor, palette) ?? series;
        Colour first = ReadColour(ref cursor, palette) ?? series;
        Colour last = ReadColour(ref cursor, palette) ?? series;
        Colour high = ReadColour(ref cursor, palette) ?? series;
        Colour low = ReadColour(ref cursor, palette) ?? series;
        double maximum = cursor.ReadDouble();
        double minimum = cursor.ReadDouble();
        double weight = cursor.ReadDouble();
        int kind = cursor.ReadInt32();
        if (cursor.IsExhausted) return null;

        return new SheetSparklineGroup
        {
            Style = new SheetSparklineStyle
            {
                Kind = kind switch
                {
                    1 => SheetSparklineKind.Column,
                    2 => SheetSparklineKind.WinLoss,
                    _ => SheetSparklineKind.Line,
                },
                LineWeight = SheetSparklineReader.LineWeight(weight),
                Series = series,
                Markers = Flag(3) ? markers : null,
                High = Flag(4) ? high : null,
                Low = Flag(5) ? low : null,
                First = Flag(6) ? first : null,
                Last = Flag(7) ? last : null,
                Negative = Flag(8) ? negative : null,
                Axis = Flag(9) ? axis : null,
            },

            // Bit 0 is the date axis, which is not followed: see `XlsxSparklines`.
            EmptyCells = ((flags >> 1) & 3) switch
            {
                1 => SheetSparklineEmptyCells.Gap,
                2 => SheetSparklineEmptyCells.Span,
                _ => SheetSparklineEmptyCells.Zero,
            },
            ShowsHidden = Flag(10),
            Maximum = ScaleOf(Flag(11), Flag(13), maximum),
            Minimum = ScaleOf(Flag(12), Flag(14), minimum),
            RightToLeft = Flag(15),
        };

        bool Flag(int bit) => (flags & (1 << bit)) != 0;

        static SheetSparklineScale ScaleOf(bool isOwn, bool isGroup, double stated)
            => isOwn || isGroup || !double.IsFinite(stated) ? new(null, isGroup) : new(stated, false);
    }

    /// <summary>A <c>BrtColor</c> ([MS-XLSB] 2.4.337), or null for an automatic one.</summary>
    /// <remarks>
    /// The theme's slots are numbered as SpreadsheetML numbers them, light before dark, which is how
    /// <c>XlsColor::importColor</c> reads both formats (<c>sc/source/filter/oox/stylesbuffer.cxx</c>).
    /// </remarks>
    private static Colour? ReadColour(ref Biff12Cursor cursor, XlsxPalette palette)
    {
        int type = cursor.ReadByte();
        int index = cursor.ReadByte();
        double tint = unchecked((short)cursor.ReadUInt16()) / 32767.0;
        uint rgb = ((uint)cursor.ReadByte() << 16) | ((uint)cursor.ReadByte() << 8) | cursor.ReadByte();
        cursor.Skip(1);

        // An indexed colour also states what it stands for, unless the low bit says it does not.
        Colour? colour = (type >> 1) switch
        {
            1 => (type & 1) != 0 ? Colour.FromRgb(rgb) : palette.Indexed(index),
            2 => Colour.FromRgb(rgb),
            3 => palette.Theme(index),
            _ => null,
        };

        return colour is { } found && Math.Abs(tint) >= 0.0001 ? XlsxTint.Apply(found, tint) : colour;
    }

    /// <summary>What a worksheet's cells hold, as the numbers a chart takes them for.</summary>
    private static SheetConditions.Sheet ReadValues(byte[] part, IReadOnlyList<string> strings)
    {
        SheetConditions.Sheet sheet = new();
        bool inData = false;
        int row = -1;
        int column = -1;

        foreach (Biff12Record record in Biff12Stream.Records(part))
        {
            OfficeOperation.Poll();
            if (record.Id is Biff12.SheetData or Biff12.SheetData + 1) inData = record.Id == Biff12.SheetData;
            if (!inData) continue;

            Biff12Cursor cursor = new(record.Data.Span);
            if (record.Id == Biff12.Row)
            {
                row = cursor.ReadInt32();
                column = -1;
                continue;
            }

            XlsbSheetReader.CellShape shape = XlsbSheetReader.ShapeOf(record.Id);
            if (shape == XlsbSheetReader.CellShape.NotACell) continue;
            column = shape == XlsbSheetReader.CellShape.Multi ? column + 1 : cursor.ReadInt32();
            cursor.Skip(4);

            sheet.Set(row, column, record.Id switch
            {
                Biff12.CellRk or Biff12.MultCellRk
                    => SheetConditions.Value.OfNumber(MsBinary.BiffRecordReader.RkValue(cursor.ReadInt32())),
                Biff12.CellDouble or Biff12.MultCellDouble or Biff12.FormulaDouble
                    => SheetConditions.Value.OfNumber(cursor.ReadDouble()),
                Biff12.CellBool or Biff12.MultCellBool or Biff12.FormulaBool
                    => SheetConditions.Value.OfNumber(cursor.ReadByte() != 0 ? 1 : 0),
                Biff12.CellError or Biff12.MultCellError or Biff12.FormulaError => SheetConditions.Value.Error,
                Biff12.CellSi or Biff12.MultCellSi
                    => SheetConditions.Value.OfText(strings.ElementAtOrDefault(cursor.ReadInt32()) ?? string.Empty),
                Biff12.CellBlank or Biff12.MultCellBlank => SheetConditions.Value.Blank,
                _ => SheetConditions.Value.OfText(string.Empty),
            });
        }

        return sheet;
    }
}
