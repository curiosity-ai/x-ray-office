using System.IO.Compression;
using System.Text;
using XRay.Office.Core.Documents;
using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// The empty paragraph OOXML makes mandatory after a nested table, and the two conditions that
/// decide whether LibreOffice lays it out.
/// </summary>
/// <remarks>
/// <para>
/// A <c>w:tc</c> may not end with a <c>w:tbl</c>, so Word writes an empty paragraph after every
/// nested table whether or not the author put one there. LibreOffice does not lay that paragraph
/// out, and the difference is a whole line per nested table: on
/// <c>UG.CAO.00133 … Language.docx</c>'s header the row is 26.35 pt in the reference against our
/// 36.65 before this, drawn as three vertical cell edges the operator diff pairs exactly.
/// </para>
/// <para>
/// <strong>The rule was read off the reference, not off the specification</strong>, by mutating that
/// one real cell seven ways and measuring the drawn cell edges in both PDFs
/// (<c>dotnet/probes/words-r44/header-row-mutations.py</c>). The two cases that pin it are the last
/// two below: a trailing paragraph carrying text is laid out, and *two* trailing empty paragraphs
/// are **both** laid out, because the last of them follows a paragraph rather than a table. A rule
/// stated as "drop a cell's trailing empty paragraph" or as "drop an empty paragraph after a table"
/// fails one of those.
/// </para>
/// </remarks>
public sealed class NestedTableFillerTests
{
    [Fact]
    public void TheEmptyParagraphAfterANestedTableIsNotLaidOut()
    {
        IReadOnlyList<PageBlock> cell = Cell("<w:tbl><w:tblGrid><w:gridCol w:w=\"2000\"/></w:tblGrid>"
            + "<w:tr><w:tc><w:p><w:r><w:t>inner</w:t></w:r></w:p></w:tc></w:tr></w:tbl>"
            + "<w:p/>");

        cell.Count.ShouldBe(1);
        cell[0].ShouldBeOfType<PageTable>();
    }

    [Fact]
    public void ATrailingParagraphWithTextIsLaidOut()
    {
        IReadOnlyList<PageBlock> cell = Cell("<w:tbl><w:tblGrid><w:gridCol w:w=\"2000\"/></w:tblGrid>"
            + "<w:tr><w:tc><w:p><w:r><w:t>inner</w:t></w:r></w:p></w:tc></w:tr></w:tbl>"
            + "<w:p><w:r><w:t>after</w:t></w:r></w:p>");

        cell.Count.ShouldBe(2);
        cell[1].ShouldBeOfType<PageParagraph>().Text.ShouldBe("after");
    }

    /// <summary>
    /// Two trailing empty paragraphs are both kept, because the last follows a paragraph.
    /// </summary>
    /// <remarks>
    /// The measurement: LibreOffice draws that cell 49.55 pt tall against 26.35 for the same table
    /// with one trailing paragraph — 23.2 pt more, which is two of its lines and not one. So the
    /// mandatory filler is identified by *what precedes it*, not merely by being last and empty.
    /// </remarks>
    [Fact]
    public void TwoTrailingEmptyParagraphsAreBothLaidOut()
    {
        IReadOnlyList<PageBlock> cell = Cell("<w:tbl><w:tblGrid><w:gridCol w:w=\"2000\"/></w:tblGrid>"
            + "<w:tr><w:tc><w:p><w:r><w:t>inner</w:t></w:r></w:p></w:tc></w:tr></w:tbl>"
            + "<w:p/><w:p/>");

        cell.Count.ShouldBe(3);
        cell.OfType<PageParagraph>().Count().ShouldBe(2);
    }

    /// <summary>
    /// An empty paragraph before the nested table survives; only the trailing one goes.
    /// </summary>
    [Fact]
    public void AnEmptyParagraphBeforeTheNestedTableSurvives()
    {
        IReadOnlyList<PageBlock> cell = Cell("<w:p/>"
            + "<w:tbl><w:tblGrid><w:gridCol w:w=\"2000\"/></w:tblGrid>"
            + "<w:tr><w:tc><w:p><w:r><w:t>inner</w:t></w:r></w:p></w:tc></w:tr></w:tbl>"
            + "<w:p/>");

        cell.Count.ShouldBe(2);
        cell[0].ShouldBeOfType<PageParagraph>();
        cell[1].ShouldBeOfType<PageTable>();
    }

    /// <summary>
    /// A cell of nothing but one empty paragraph keeps it — there is no table for it to follow.
    /// </summary>
    /// <remarks>
    /// The control the rule needs most: an empty cell is how every form in this corpus leaves room to
    /// write, and dropping its paragraph would collapse the row.
    /// </remarks>
    [Fact]
    public void ACellHoldingOnlyAnEmptyParagraphKeepsIt()
    {
        IReadOnlyList<PageBlock> cell = Cell("<w:p/>");

        cell.Count.ShouldBe(1);
        cell[0].ShouldBeOfType<PageParagraph>();
    }

    /// <summary>The same paragraph in a DOC, where it is every bit as mandatory.</summary>
    /// <remarks>Each row of 762.doc stood a line too tall in the planning list's 23 pages.</remarks>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 3)]
    public void ADocDropsItToo(int empties, int blocks)
    {
        const ushort InTable = 0x2416, Depth = 0x6649, InnerCell = 0x244B, InnerRowEnd = 0x244C, RowEnd = 0x2417;
        byte[] definition = MiniDoc.Sprm(0xD608, [26, 0, 1, 0, 0, 0xD0, 0x07, .. new byte[20]]);
        byte[] outer = MiniDoc.Sprm(InTable, 1);
        byte[] inner = [.. outer, .. MiniDoc.Sprm32(Depth, 2)];

        MiniDoc document = new MiniDoc()
            .Paragraph("inner", [.. inner, .. MiniDoc.Sprm(InnerCell, 1)])
            .Paragraph("", [.. inner, .. MiniDoc.Sprm(InnerCell, 1), .. MiniDoc.Sprm(InnerRowEnd, 1), .. definition]);
        for (int i = 1; i < empties; i++) document.Paragraph("", outer);

        Outer(document
            .Paragraph("", outer, end: '\a')
            .Paragraph("", [.. outer, .. MiniDoc.Sprm(RowEnd, 1), .. definition], end: '\a')
            .Paragraph("After").Layout()).Count.ShouldBe(blocks);
    }

    /// <summary>And in an RTF.</summary>
    [Fact]
    public void AnRtfDropsItToo()
        => Outer(Pages(Encoding.ASCII.GetBytes(
            @"{\rtf1\ansi\trowd\cellx5000\pard\intbl\itap2 inner\nestcell"
            + @"{\*\nesttableprops\trowd\cellx2000\nestrow}\pard\intbl\cell\row\pard After\par}"), "filler.rtf"))
            .ShouldHaveSingleItem().ShouldBeOfType<PageTable>();

    /// <summary>
    /// An ODF document states the setting. Without the item it predates it and the paragraph is the
    /// author's (<c>xmlimp.cxx</c>:1603-1604); without any settings Writer's default, on, stands.
    /// </summary>
    [Theory]
    [InlineData("true", 1)]
    [InlineData("false", 2)]
    [InlineData("", 2)]
    [InlineData(null, 1)]
    public void AnOdfDocumentSaysWhetherItDoes(string? stated, int blocks)
    {
        string item = stated is null or "" ? "" :
            $"""<config:config-item config:name="CollapseEmptyCellPara" config:type="boolean">{stated}</config:config-item>""";
        string settings = stated is null ? "" :
            $"""<office:settings><config:config-item-set config:name="ooo:configuration-settings">{item}</config:config-item-set></office:settings>""";

        string document = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0"
                xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0"
                xmlns:config="urn:oasis:names:tc:opendocument:xmlns:config:1.0"
                xmlns:ooo="http://openoffice.org/2004/office"
                office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.text">{settings}<office:body><office:text>
            <table:table><table:table-column/><table:table-row><table:table-cell>
              <table:table><table:table-column/><table:table-row><table:table-cell><text:p>inner</text:p></table:table-cell></table:table-row></table:table>
              <text:p/>
            </table:table-cell></table:table-row></table:table><text:p>After</text:p></office:text></office:body></office:document>
            """;

        Outer(Pages(Encoding.UTF8.GetBytes(document), "filler.fodt")).Count.ShouldBe(blocks);
    }

    private static IReadOnlyList<PageBlock> Outer(WordProcessingPages pages)
        => pages.Blocks.OfType<PageTable>().First().Rows[0].Cells[0].Blocks;

    private static WordProcessingPages Pages(byte[] file, string name)
    {
        using DocumentSource source = DocumentSource.FromStream(new MemoryStream(file), name);
        using IDocument document = new WordProcessingReader().Read(source);
        return (WordProcessingPages)((IPaginatedDocument)document).Layout();
    }

    private static IReadOnlyList<PageBlock> Cell(string content)
    {
        using IDocument document = Open(content);
        WordProcessingPages pages = (WordProcessingPages)((IPaginatedDocument)document).Layout();

        return pages.Blocks.OfType<PageTable>().First().Rows[0].Cells[0].Blocks;
    }

    private static IDocument Open(string content)
    {
        MemoryStream package = BuildPackage(content);
        using DocumentSource source = DocumentSource.FromStream(package, "filler.docx");
        return new WordProcessingReader().Read(source);
    }

    private static MemoryStream BuildPackage(string content)
    {
        const string ContentTypes = """
            <?xml version="1.0" encoding="UTF-8"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels"
                       ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
              <Default Extension="xml" ContentType="application/xml"/>
              <Override PartName="/word/document.xml"
                        ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
            </Types>
            """;

        const string RootRelationships = """
            <?xml version="1.0" encoding="UTF-8"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Target="word/document.xml"
                            Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"/>
            </Relationships>
            """;

        string document = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:body>
                <w:tbl>
                  <w:tblGrid><w:gridCol w:w="6000"/></w:tblGrid>
                  <w:tr>
                    <w:tc>{content}</w:tc>
                  </w:tr>
                </w:tbl>
                <w:p><w:r><w:t>body</w:t></w:r></w:p>
              </w:body>
            </w:document>
            """;

        MemoryStream result = new();
        using (ZipArchive archive = new(result, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, "[Content_Types].xml", ContentTypes);
            Write(archive, "_rels/.rels", RootRelationships);
            Write(archive, "word/document.xml", document);
        }

        result.Position = 0;
        return result;

        static void Write(ZipArchive archive, string name, string content)
        {
            using Stream entry = archive.CreateEntry(name).Open();
            entry.Write(Encoding.UTF8.GetBytes(content));
        }
    }
}
