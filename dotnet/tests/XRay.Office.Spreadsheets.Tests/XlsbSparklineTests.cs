using System.IO.Compression;
using System.Text;
using XRay.Office.Core;
using XRay.Office.Core.Documents;
using XRay.Office.Core.Extraction;
using XRay.Office.Core.Graphics;
using XRay.Office.Spreadsheets.Layout;
using XRay.Office.TestKit;
using Shouldly;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>
/// The sparklines of a binary workbook, written record by record from [MS-XLSB].
/// </summary>
/// <remarks>
/// Nothing on the machine writes such a file: LibreOffice reads the format only, and skips these records.
/// Each group is therefore compared with the same group in an <c>.xlsx</c>.
/// </remarks>
public class XlsbSparklineTests
{
    private const int AreaToken = 0x3B;
    private const int CellToken = 0x3A;
    private const int NameToken = 0x23;

    private static SpreadsheetPages Open(byte[] package)
    {
        using IDocument document = new SpreadsheetReader().Read(DocumentSource.FromBytes(package, "synthetic.xlsb"));
        return (SpreadsheetPages)((IPaginatedDocument)document).Layout();
    }

    private static SheetSparkline Only(byte[] sheet, params byte[][] more)
        => Open(Package([sheet, .. more])).Sheets[0].Sparklines.ShouldHaveSingleItem().Value;

    [Theory]
    [InlineData(0, "line")]
    [InlineData(1, "column")]
    [InlineData(2, "stacked")]
    public void AGroupIsDrawnAsAnXlsxsIs(int kind, string type)
    {
        // Every point picked out, the axis shown, empty cells joined, one end shared and one stated.
        const int Flags = (2 << 1) | (0x7F << 3) | (1 << 10) | (1 << 13) | (1 << 15);
        SpreadsheetPages binary = Open(Package(
            [[.. Column(5, 9.140625, isHidden: false),
              .. Sheet([Group(Flags, kind, minimum: -7, weight: 2.25, Sparkline(0, 5, Area(0, 0, 0, 0, 4)))])]]));

        SpreadsheetPages text = new SyntheticWorkbook().Sheet(
            "One",
            "<cols><col min=\"6\" max=\"6\" width=\"9.140625\"/></cols><sheetData><row r=\"1\" ht=\"30\" customHeight=\"1\">"
            + "<c r=\"A1\"><v>1</v></c><c r=\"B1\"><v>4</v></c><c r=\"C1\"><v>-2</v></c><c r=\"E1\"><v>3</v></c>"
            + "</row></sheetData><extLst><ext><x14:sparklineGroups xmlns:x14=\"x\" xmlns:xm=\"y\">"
            + $"<x14:sparklineGroup type=\"{type}\" lineWeight=\"2.25\" displayEmptyCellsAs=\"span\" markers=\"1\" high=\"1\" "
            + "low=\"1\" first=\"1\" last=\"1\" negative=\"1\" displayXAxis=\"1\" displayHidden=\"1\" rightToLeft=\"1\" "
            + "minAxisType=\"custom\" manualMin=\"-7\" maxAxisType=\"group\">"
            + "<x14:colorSeries rgb=\"FF000001\"/><x14:colorNegative rgb=\"FF000002\"/><x14:colorAxis rgb=\"FF000003\"/>"
            + "<x14:colorMarkers rgb=\"FF000004\"/><x14:colorFirst rgb=\"FF000005\"/><x14:colorLast rgb=\"FF000006\"/>"
            + "<x14:colorHigh rgb=\"FF000007\"/><x14:colorLow rgb=\"FF000008\"/>"
            + "<x14:sparklines><x14:sparkline><xm:f>One!A1:E1</xm:f><xm:sqref>F1</xm:sqref></x14:sparkline></x14:sparklines>"
            + "</x14:sparklineGroup></x14:sparklineGroups></ext></extLst>").Read();

        SheetSparkline ours = binary.Sheets[0].Sparklines[(0, 5)];
        SheetSparkline theirs = text.Sheets[0].Sparklines[(0, 5)];
        ours.Style.ShouldBe(theirs.Style);
        ours.Values.ShouldBe(theirs.Values);
        ours.Values.ShouldBe([3, 0.5, -2, 4, 1]);
        (ours.Minimum, ours.Maximum).ShouldBe((-7, 4));
        (theirs.Minimum, theirs.Maximum).ShouldBe((-7, 4));

        DrawnPage drawn = binary.Drawn();
        DrawnPage same = text.Drawn();
        drawn.FilledPaths.Count.ShouldBe(5);
        drawn.FilledPaths.Select(one => Shape(one.Bounds)).ShouldBe(same.FilledPaths.Select(one => Shape(one.Bounds)));
        drawn.StrokedPaths.Count.ShouldBe(same.StrokedPaths.Count);

        static (double, double) Shape(Core.Geometry.DocRect box)
            => (Math.Round(box.Width.Points, 1), Math.Round(box.Height.Points, 1));
    }

    [Fact]
    public void AnEndIsEachSparklinesOwnUnlessTheGroupSaysOtherwise()
    {
        const int Own = (1 << 11) | (1 << 12);
        SheetSparkline one = Only(Sheet([Group(Own, 0, 0, 0.75, Sparkline(0, 5, Area(0, 0, 0, 0, 1)))]));

        (one.Minimum, one.Maximum).ShouldBe((1, 4));
        one.Style.LineWeight.Points.ShouldBe(0.75);
        one.Style.Markers.ShouldBeNull();
        one.Style.Axis.ShouldBeNull();
    }

    [Fact]
    public void ARangeMayBeOnALaterSheetWithEveryKindOfCell()
    {
        byte[] data = new Records()
            .Add(0x0091)
            .Add(0x0000, w => w.Int(3).Int(0).Short(300).Short(0).Byte(0).Int(0))
            .Add(0x0002, w => w.Int(1).Int(0).Int((7 << 2) | 2))
            .Add(0x000D, w => w.Int(0).Int((-8 << 2) | 2))
            .Add(0x0004, w => w.Int(3).Int(0).Byte(1))
            .Add(0x0003, w => w.Int(4).Int(0).Byte(0x2A))
            .Add(0x0008, w => w.Int(5).Int(0).Int(0).Short(0).Int(0))
            .Add(0x0001, w => w.Int(6).Int(0))
            .Add(0x0092)
            .ToArray();

        // Gaps stay gaps, an error too, and text counts as zero however it comes about.
        Only(Sheet([Group(1 << 1, 0, 0, 1, Sparkline(0, 5, Area(1, 3, 3, 1, 6)))]), data)
            .Values.ShouldBe([7, -8, 1, null, 0, null]);
    }

    [Fact]
    public void ARangeMayBeANameOrOneCell()
    {
        Only(Sheet([Group(0, 0, 0, 1, Sparkline(0, 5, [NameToken, 2, 0, 0, 0]))])).Values.ShouldBe([1, 4, -2]);
        Only(Sheet([Group(0, 0, 0, 1, Sparkline(0, 5, [CellToken, 0, 0, 0, 0, 0, 0, 1, 0xC0]))])).Values.ShouldBe([4]);
    }

    public static TheoryData<byte[]> OtherFormulas => new(
        [],
        [0x44, 0, 0, 0, 0, 0, 0],               // a reference to this sheet, which the format forbids
        [NameToken, 0, 0, 0, 0],                // no name
        [NameToken, 3, 0, 0, 0],                // a name that is another name
        [NameToken, 4, 0, 0, 0],                // a name relative to where it is used
        [NameToken, 99, 0, 0, 0],
        [NameToken, 1],
        Area(2, 0, 0, 0, 2),                    // another workbook's sheet
        Area(3, 0, 0, 0, 2),                    // a deleted sheet
        Area(4, 0, 0, 0, 2),                    // two sheets
        Area(9, 0, 0, 0, 2),
        Area(0, 0, 1, 0, 2),                    // a block
        Area(0, 5, 2, 0, 0),
        Area(0, 0, int.MaxValue, 0, 0),
        [.. Area(0, 0, 0, 0, 2), 0x15]);

    [Theory]
    [MemberData(nameof(OtherFormulas))]
    public void AFormulaThatIsNoAreaDrawsNothing(byte[] formula)
        => Open(Package([Sheet([Group(0, 0, 0, 1, Sparkline(0, 5, formula))])])).Sheets[0].Sparklines.ShouldBeEmpty();

    [Fact]
    public void AHiddenColumnIsLeftOut()
    {
        byte[] sheet = [.. Column(1, 9, isHidden: true), .. Sheet([Group(0, 0, 0, 1, Sparkline(0, 5, Area(0, 0, 0, 0, 2)))])];

        Only(sheet).Values.ShouldBe([1, -2]);
    }

    [Fact]
    public void RecordsCutShortOrChangedAreSurvived()
    {
        byte[] sheet = Sheet([Group((2 << 1) | (0x7F << 3), 1, 0, 1,
            Sparkline(0, 5, Area(0, 0, 0, 0, 4)), Sparkline(0, 6, [NameToken, 2, 0, 0, 0]))]);
        byte[] workbook = Workbook(1);

        for (int length = 0; length < sheet.Length; length++) _ = Open(Package([sheet[..length]])).Count;
        for (int length = 0; length < workbook.Length; length++) Survives(Package([sheet], workbook[..length]));

        Random random = new(20);
        for (int round = 0; round < 1500; round++)
        {
            byte[] changed = [.. round % 3 == 0 ? workbook : sheet];
            for (int at = 0; at < 1 + (round % 4); at++) changed[random.Next(changed.Length)] = (byte)random.Next(256);
            Survives(round % 3 == 0 ? Package([sheet], changed) : Package([changed]));
        }

        static void Survives(byte[] package)
        {
            try
            {
                _ = Open(package).Sheets.Sum(one => one.Sparklines.Count);
            }
            catch (MalformedDocumentException)
            {
            }
        }
    }

    [Fact]
    public void CountsTheRecordDoesNotHoldAreNotFollowed()
    {
        foreach (uint flags in new uint[] { 1, 2, 4, 8, 15 })
        {
            byte[] record = new Records().Add(0x0413, w => w.Int((int)flags).Int(-1).Int(0).Int(-1).Int(-1)).ToArray();
            byte[] sheet = Sheet([[.. Group(0, 0, 0, 1), .. record]]);

            Open(Package([sheet])).Sheets[0].Sparklines.ShouldBeEmpty();
        }
    }

    [Fact]
    public void ARowNoSheetHasIsPassedOver()
    {
        // Laying out the rows before it never ended: the row is a 32-bit number in the file.
        byte[] rows = new Records().Add(0x0091)
            .Add(0x0000, w => w.Int(0x2B000000).Int(0).Short(300).Short(0).Byte(0).Int(0))
            .Add(0x0005, w => w.Int(0).Int(0).Double(1))
            .Add(0x0000, w => w.Int(1).Int(0).Short(300).Short(0).Byte(0).Int(0))
            .Add(0x0005, w => w.Int(0).Int(0).Double(2))
            .Add(0x0092).ToArray();

        using IDocument document = new SpreadsheetReader().Read(
            DocumentSource.FromBytes(Package([rows]), "synthetic.xlsb"));

        ContentTable table = document.Content.Children.OfType<ContentSection>().Single()
            .Children.OfType<ContentTable>().Single();
        table.Children.Cast<ContentTableRow>().Max(row => row.Index).ShouldBe(1);
    }

    // ---- The writing side -----------------------------------------------------------------------

    /// <summary>A worksheet part: one row of 1, 4, -2, nothing and 3, then the groups.</summary>
    private static byte[] Sheet(byte[][] groups)
    {
        Records sheet = new Records()
            .Add(0x0091)
            .Add(0x0000, w => w.Int(0).Int(0).Short(600).Short(0x2000).Byte(0).Int(0))
            .Add(0x0005, w => w.Int(0).Int(0).Double(1))
            .Add(0x0005, w => w.Int(1).Int(0).Double(4))
            .Add(0x0009, w => w.Int(2).Int(0).Double(-2).Short(0).Int(0))
            .Add(0x0005, w => w.Int(4).Int(0).Double(3))
            .Add(0x0092)
            .Add(0x0023, w => w.Int(14 << 16))      // BrtFRTBegin, with the version that added them
            .Add(0x0422);
        return [.. sheet.ToArray(), .. groups.SelectMany(one => one), .. new Records().Add(0x0423).Add(0x0024).ToArray()];
    }

    private static byte[] Column(int column, double width, bool isHidden)
        => new Records().Add(0x003C, w => w.Int(column).Int(column).Int((int)(width * 256)).Int(0).Short(isHidden ? 1 : 0))
            .ToArray();

    /// <summary><c>BrtBeginSparklineGroup</c> to its end. The eight colours are 1 to 8.</summary>
    private static byte[] Group(int flags, int kind, double minimum, double weight, params byte[][] sparklines)
    {
        Records begin = new Records().Add(0x0411, w =>
        {
            w.Int(0).Short(flags);
            for (byte colour = 1; colour <= 8; colour++) w.Byte(0x05).Byte(0).Short(0).Byte(0).Byte(0).Byte(colour).Byte(255);
            w.Double(0).Double(minimum).Double(weight).Int(kind);
        }).Add(0x0420);
        return [.. begin.ToArray(), .. sparklines.SelectMany(one => one), .. new Records().Add(0x0421).Add(0x0412).ToArray()];
    }

    /// <summary><c>BrtSparkline</c>: a header with one range, the cell, and one formula.</summary>
    private static byte[] Sparkline(int row, int column, byte[] formula)
        => new Records().Add(0x0413, w =>
        {
            w.Int(2 | 4);
            w.Int(1).Int(2).Int(1).Int(row).Int(row).Int(column).Int(column);
            w.Int(1).Int(2).Int(formula.Length).Int(0);
            foreach (byte one in formula) w.Byte(one);
        }).ToArray();

    private static byte[] Area(int sheet, int firstRow, int lastRow, int firstColumn, int lastColumn)
        => new Payload().Byte(AreaToken).Short(sheet).Int(firstRow).Int(lastRow)
            .Short(firstColumn).Short(lastColumn).ToArray();

    private static byte[] Workbook(int sheets)
    {
        Records workbook = new Records().Add(0x0083).Add(0x0099, w => w.Int(0).Int(0).Int(0)).Add(0x008F);
        for (int at = 1; at <= sheets; at++)
            workbook.Add(0x009C, w => w.Int(0).Int(at).Text($"rId{at}").Text($"Sheet{at}"));

        // Another workbook and this one; then the first sheet, the second, one of the other workbook,
        // a deleted one, and the first two together.
        workbook.Add(0x0090).Add(0x0163, w => w.Text("rId9")).Add(0x0165).Add(0x016A, w => w.Int(5)
            .Int(1).Int(0).Int(0).Int(1).Int(1).Int(1).Int(0).Int(0).Int(0).Int(1).Int(-1).Int(-1).Int(1).Int(0).Int(1));

        Name("Other", [0x17, 0, 0]);
        Name("Range", Area(0, 0, 0, 0, 2));
        Name("Again", [NameToken, 2, 0, 0, 0]);
        Name("Offset", new Payload().Byte(AreaToken).Short(0).Int(0).Int(0).Short(0xC000).Short(0xC002).ToArray());
        return workbook.Add(0x0084).ToArray();

        void Name(string name, byte[] formula) => workbook.Add(0x0027, w =>
        {
            w.Int(0).Byte(0).Int(-1).Text(name).Int(formula.Length);
            foreach (byte one in formula) w.Byte(one);
            w.Int(0).Int(-1);
        });
    }

    private static byte[] Package(byte[][] sheets, byte[]? workbook = null)
    {
        using MemoryStream buffer = new();
        using (ZipArchive archive = new(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            string links = "";
            for (int at = 1; at <= sheets.Length; at++)
            {
                links += $"<Relationship Id=\"rId{at}\" Type=\"{Office}/worksheet\" Target=\"worksheets/sheet{at}.bin\"/>";
                Write($"xl/worksheets/sheet{at}.bin", sheets[at - 1]);
            }

            Write("xl/workbook.bin", workbook ?? Workbook(sheets.Length));
            Write("xl/_rels/workbook.bin.rels", Links(links));
            Write("_rels/.rels", Links($"<Relationship Id=\"rId1\" Type=\"{Office}/officeDocument\" Target=\"xl/workbook.bin\"/>"));
            Write("[Content_Types].xml", Encoding.UTF8.GetBytes(
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Default Extension=\"bin\" ContentType=\"application/vnd.ms-excel.sheet.binary.macroEnabled.main\"/></Types>"));

            void Write(string name, byte[] content)
            {
                using Stream entry = archive.CreateEntry(name).Open();
                entry.Write(content);
            }
        }

        return buffer.ToArray();

        static byte[] Links(string content) => Encoding.UTF8.GetBytes(
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" + content + "</Relationships>");
    }

    /// <summary>Records in the format's framing: an identifier and a size of seven bits a byte.</summary>
    private sealed class Records
    {
        private readonly List<byte> _bytes = [];

        public byte[] ToArray() => [.. _bytes];

        public Records Add(int id, Action<Payload>? body = null)
        {
            Payload payload = new();
            body?.Invoke(payload);
            byte[] bytes = payload.ToArray();
            Compressed(id);
            Compressed(bytes.Length);
            _bytes.AddRange(bytes);
            return this;
        }

        private void Compressed(int value)
        {
            for (; value > 0x7F; value >>= 7) _bytes.Add((byte)(value | 0x80));
            _bytes.Add((byte)value);
        }
    }

    private sealed class Payload
    {
        private readonly List<byte> _bytes = [];

        public byte[] ToArray() => [.. _bytes];

        public Payload Byte(int value) { _bytes.Add((byte)value); return this; }

        public Payload Short(int value) { _bytes.AddRange(BitConverter.GetBytes((ushort)value)); return this; }

        public Payload Int(int value) { _bytes.AddRange(BitConverter.GetBytes(value)); return this; }

        public Payload Double(double value) { _bytes.AddRange(BitConverter.GetBytes(value)); return this; }

        public Payload Text(string text)
        {
            Int(text.Length);
            _bytes.AddRange(Encoding.Unicode.GetBytes(text));
            return this;
        }
    }
}
