using XRay.Office.Spreadsheets.Layout;

namespace XRay.Office.Spreadsheets.Xlsb;

/// <summary>
/// The workbook's tables a formula's tokens index: its supporting links, the sheets they are
/// asked for, and its defined names ([MS-XLSB] 2.2.7, 2.4.672 and 2.4.718).
/// </summary>
/// <remarks>
/// Only a formula that is one reference is resolved, which is what a sparkline's data range is.
/// Nothing here evaluates anything.
/// </remarks>
internal sealed class XlsbReferences
{
    private readonly List<bool> _isThisWorkbook = [];
    private readonly List<(uint Link, int First, int Last)> _sheets = [];
    private readonly List<ReadOnlyMemory<byte>> _names = [];

    /// <summary>Takes what one record of the workbook part adds to the tables.</summary>
    public void Add(Biff12Record record)
    {
        Biff12Cursor cursor = new(record.Data.Span);
        switch (record.Id)
        {
            case Biff12.SupportingBook or Biff12.SupportingSame or Biff12.SupportingAddIn:
                _isThisWorkbook.Add(false);
                break;

            case Biff12.SupportingSelf:
                _isThisWorkbook.Add(true);
                break;

            case Biff12.ExternSheet:
            {
                int count = cursor.ReadInt32();
                for (int at = 0; at < count && cursor.Remaining >= 12; at++)
                    _sheets.Add((cursor.ReadUInt32(), cursor.ReadInt32(), cursor.ReadInt32()));
                break;
            }

            case Biff12.DefinedName:
                // Kept even when it is not readable, because a formula names one by its position.
                _names.Add(record.Data);
                break;
        }
    }

    /// <summary>The one area a formula is, or null when it is anything else.</summary>
    /// <param name="tokens">The formula's tokens.</param>
    public (int Sheet, SheetRange Range)? AreaOf(ReadOnlySpan<byte> tokens) => AreaOf(tokens, isName: false);

    private (int Sheet, SheetRange Range)? AreaOf(ReadOnlySpan<byte> tokens, bool isName)
    {
        const int Name = 0x03;
        const int Reference = 0x1A;
        const int Area = 0x1B;

        // The low five bits are the token and the next two the class of the value it is read for.
        Biff12Cursor cursor = new(tokens);
        int token = cursor.ReadByte() & 0x1F;

        if (token == Name && !isName)
        {
            uint index = cursor.ReadUInt32();
            return index == 0 || index > _names.Count || cursor.IsExhausted
                ? null
                : AreaOf(BodyOf(_names[(int)index - 1].Span), isName: true);
        }

        if (token is not (Reference or Area)) return null;

        int sheet = cursor.ReadUInt16();
        int firstRow = cursor.ReadInt32();
        int lastRow = token == Area ? cursor.ReadInt32() : firstRow;
        int firstColumn = cursor.ReadUInt16();
        int lastColumn = token == Area ? cursor.ReadUInt16() : firstColumn;
        if (cursor.IsExhausted || cursor.Remaining > 0 || sheet >= _sheets.Count) return null;

        // The top two bits of a column say which half of the address is relative. A name states
        // that half as an offset from wherever it is used, which is no one area.
        const int Relative = 0xC000;
        if (isName && ((firstColumn | lastColumn) & Relative) != 0) return null;

        (uint link, int first, int last) = _sheets[sheet];
        if (link >= _isThisWorkbook.Count || !_isThisWorkbook[(int)link] || first < 0 || first != last) return null;

        SheetRange range = new(firstColumn & ~Relative, firstRow, lastColumn & ~Relative, lastRow);
        return firstRow < 0 || lastRow < firstRow || lastRow > SheetAddress.MaxRow
               || range.LastColumn < range.FirstColumn
            ? null
            : (first, range);
    }

    /// <summary>The tokens of a name's formula.</summary>
    /// <remarks>The flags, a shortcut key and the sheet the name belongs to come before the name itself.</remarks>
    private static ReadOnlySpan<byte> BodyOf(ReadOnlySpan<byte> record)
    {
        Biff12Cursor cursor = new(record);
        cursor.Skip(4 + 1 + 4);
        uint characters = cursor.ReadUInt32();
        if (characters > int.MaxValue) return [];
        cursor.ReadBytes(characters * 2);
        return cursor.ReadBytes(cursor.ReadUInt32());
    }
}
