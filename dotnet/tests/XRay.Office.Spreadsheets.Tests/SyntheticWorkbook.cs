using System.Globalization;
using System.IO.Compression;
using System.Text;
using XRay.Office.Core.Documents;
using XRay.Office.Spreadsheets.Layout;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>A small <c>.xlsx</c> written from its parts' XML, for a test of the whole reader.</summary>
internal sealed class SyntheticWorkbook
{
    private const string Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Rns = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>A picture of one red pixel.</summary>
    public const string RedPixel =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGP4z8AAAAMBAQDJ/pLvAAAAAElFTkSuQmCC";

    /// <summary>Relationships of parts that are not sheets, by the part's name below <c>xl/</c>.</summary>
    public Dictionary<string, (string Type, string Target, string Content)> Linked { get; } = [];

    private readonly List<(string Name, string Body, string[] Tables, (string Type, string Target, string? Content)[] Parts)>
        _sheets = [];

    /// <summary>The children of <c>styleSheet</c>.</summary>
    public string Styles { get; init; } =
        "<fonts count=\"1\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>"
        + "<fills count=\"1\"><fill><patternFill patternType=\"none\"/></fill></fills>"
        + "<borders count=\"1\"><border/></borders>"
        + "<cellXfs count=\"1\"><xf fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellXfs>";

    /// <summary>The children of <c>definedNames</c>.</summary>
    public string Names { get; init; } = string.Empty;

    /// <summary>Adds a sheet from the children of its <c>worksheet</c>.</summary>
    /// <param name="name">The sheet's name.</param>
    /// <param name="body">The children, up to and not including <c>tableParts</c>.</param>
    /// <param name="tables">The sheet's <c>table</c> parts, whole.</param>
    /// <param name="parts">
    /// Its other parts, as rId1, rId2 and so on: the relationship's type, the part's name below
    /// <c>xl/</c> and its content, which is base 64 for a <c>.png</c>. One without content is an
    /// external target, or a part another sheet writes.
    /// </param>
    public SyntheticWorkbook Sheet(
        string name, string body, string[]? tables = null,
        (string Type, string Target, string? Content)[]? parts = null)
    {
        _sheets.Add((name, body, tables ?? [], parts ?? []));
        return this;
    }

    /// <summary>A <c>table</c> part.</summary>
    public static string Table(string reference, string style, string attributes = "", string info = "")
        => $"<table xmlns=\"{Ns}\" id=\"1\" name=\"T\" displayName=\"T\" ref=\"{reference}\" {attributes}>"
           + $"<tableStyleInfo name=\"{style}\" {info}/></table>";

    /// <summary>Writes the package, reads it back and lays it out.</summary>
    public SpreadsheetPages Read()
    {
        using IPaginatedDocument document = (IPaginatedDocument)new SpreadsheetReader().Read(
            DocumentSource.FromBytes(ToBytes(), "synthetic.xlsx"));

        return (SpreadsheetPages)document.Layout();
    }

    /// <summary>The package.</summary>
    public byte[] ToBytes()
    {
        using MemoryStream buffer = new();
        using (ZipArchive archive = new(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            StringBuilder types = new();
            StringBuilder sheets = new();
            StringBuilder links = new();
            int table = 0;

            for (int at = 0; at < _sheets.Count; at++)
            {
                var sheet = _sheets[at];
                string part = $"xl/worksheets/sheet{at + 1}.xml";
                types.Append(CultureInfo.InvariantCulture,
                    $"<Override PartName=\"/{part}\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
                sheets.Append(CultureInfo.InvariantCulture,
                    $"<sheet name=\"{sheet.Name}\" sheetId=\"{at + 1}\" r:id=\"rId{at + 1}\"/>");
                links.Append(CultureInfo.InvariantCulture,
                    $"<Relationship Id=\"rId{at + 1}\" Type=\"{Rns}/worksheet\" Target=\"/{part}\"/>");

                StringBuilder own = new();
                StringBuilder tableParts = new();
                for (int one = 0; one < sheet.Parts.Length; one++)
                {
                    (string type, string target, string? content) = sheet.Parts[one];
                    own.Append(CultureInfo.InvariantCulture,
                        $"<Relationship Id=\"rId{one + 1}\" Type=\"{Rns}/{type}\" Target=\"/xl/{target}\"/>");
                    if (content is not null) Write(archive, "xl/" + target, content);
                }

                foreach (string markup in sheet.Tables)
                {
                    string target = $"xl/tables/table{++table}.xml";
                    types.Append(CultureInfo.InvariantCulture,
                        $"<Override PartName=\"/{target}\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml\"/>");
                    own.Append(CultureInfo.InvariantCulture,
                        $"<Relationship Id=\"tId{table}\" Type=\"{Rns}/table\" Target=\"/{target}\"/>");
                    tableParts.Append(CultureInfo.InvariantCulture, $"<tablePart r:id=\"tId{table}\"/>");
                    Write(archive, target, markup);
                }

                Write(archive, part,
                    $"<worksheet xmlns=\"{Ns}\" xmlns:r=\"{Rns}\">{sheet.Body}"
                    + (sheet.Tables.Length == 0 ? "" : $"<tableParts>{tableParts}</tableParts>")
                    + "</worksheet>");
                Write(archive, $"xl/worksheets/_rels/sheet{at + 1}.xml.rels", Relationships(own.ToString()));
            }

            foreach ((string owner, (string type, string target, string content)) in Linked)
            {
                int slash = owner.LastIndexOf('/');
                Write(archive, $"xl/{owner[..slash]}/_rels/{owner[(slash + 1)..]}.rels", Relationships(
                    $"<Relationship Id=\"rId1\" Type=\"{Rns}/{type}\" Target=\"/xl/{target}\"/>"));
                Write(archive, "xl/" + target, content);
            }

            links.Append(CultureInfo.InvariantCulture,
                $"<Relationship Id=\"sId\" Type=\"{Rns}/styles\" Target=\"/xl/styles.xml\"/>");
            Write(archive, "xl/styles.xml", $"<styleSheet xmlns=\"{Ns}\">{Styles}</styleSheet>");
            Write(archive, "xl/workbook.xml",
                $"<workbook xmlns=\"{Ns}\" xmlns:r=\"{Rns}\"><sheets>{sheets}</sheets>"
                + $"<definedNames>{Names}</definedNames></workbook>");
            Write(archive, "xl/_rels/workbook.xml.rels", Relationships(links.ToString()));
            Write(archive, "_rels/.rels", Relationships(
                $"<Relationship Id=\"rId1\" Type=\"{Rns}/officeDocument\" Target=\"xl/workbook.xml\"/>"));
            Write(archive, "[Content_Types].xml",
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
                + "<Default Extension=\"png\" ContentType=\"image/png\"/>"
                + "<Default Extension=\"vml\" ContentType=\"application/vnd.openxmlformats-officedocument.vmlDrawing\"/>"
                + "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>"
                + "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>"
                + types + "</Types>");
        }

        return buffer.ToArray();

        static string Relationships(string content)
            => "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
               + content + "</Relationships>";

        static void Write(ZipArchive archive, string name, string content)
        {
            using Stream entry = archive.CreateEntry(name).Open();
            entry.Write(name.EndsWith(".png", StringComparison.Ordinal)
                ? Convert.FromBase64String(content)
                : Encoding.UTF8.GetBytes(content));
        }
    }
}

/// <summary>What a page of a laid out workbook draws.</summary>
internal static class SyntheticPages
{
    public static TestKit.DrawnPage Drawn(this SpreadsheetPages pages, int index = 0)
    {
        TestKit.RecordingDrawingSink sink = new();
        pages.Pages[index].Draw(sink);
        return sink.Pages[0];
    }
}
