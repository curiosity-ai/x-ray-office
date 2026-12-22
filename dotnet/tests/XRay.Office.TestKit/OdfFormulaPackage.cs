using System.IO.Compression;
using System.Text;

namespace XRay.Office.TestKit;

/// <summary>Writes an OpenDocument package that embeds one MathML formula, at <c>Object 1</c>.</summary>
public static class OdfFormulaPackage
{
    private const string Namespaces =
        "xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" "
        + "xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" "
        + "xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\" "
        + "xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" "
        + "xmlns:xlink=\"http://www.w3.org/1999/xlink\" "
        + "xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" "
        + "xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" "
        + "xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" office:version=\"1.2\"";

    /// <summary>Writes the package.</summary>
    /// <param name="kind">The document's kind: <c>text</c>, <c>presentation</c> or <c>spreadsheet</c>.</param>
    /// <param name="content">The children of <c>office:document-content</c>.</param>
    /// <param name="mathMl">The children of the formula's <c>math</c> element.</param>
    /// <param name="settings">The formula's settings, by name, or null for no settings part.</param>
    public static MemoryStream Write(
        string kind, string content, string mathMl, IReadOnlyDictionary<string, string>? settings = null)
    {
        MemoryStream stream = new();
        using (ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            string mime = "application/vnd.oasis.opendocument." + kind;
            Add("mimetype", mime, CompressionLevel.NoCompression);
            Add("content.xml", $"<office:document-content {Namespaces}>{content}</office:document-content>");
            Add("Object 1/content.xml", $"<math xmlns=\"http://www.w3.org/1998/Math/MathML\">{mathMl}</math>");
            if (settings is not null)
            {
                Add("Object 1/settings.xml",
                    "<office:document-settings xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" "
                    + "xmlns:config=\"urn:oasis:names:tc:opendocument:xmlns:config:1.0\"><office:settings>"
                    + "<config:config-item-set config:name=\"ooo:configuration-settings\">"
                    + string.Concat(settings.Select(one =>
                        $"<config:config-item config:name=\"{one.Key}\">{one.Value}</config:config-item>"))
                    + "</config:config-item-set></office:settings></office:document-settings>");
            }

            Add("META-INF/manifest.xml",
                "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\">"
                + $"<manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"{mime}\"/></manifest:manifest>");

            void Add(string name, string text, CompressionLevel level = CompressionLevel.Optimal)
            {
                using Stream entry = zip.CreateEntry(name, level).Open();
                entry.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>A frame that holds the formula.</summary>
    /// <param name="attributes">Further attributes of the <c>draw:frame</c>.</param>
    public static string Frame(string attributes)
        => $"<draw:frame {attributes}><draw:object xlink:href=\"./Object 1\"/></draw:frame>";
}
