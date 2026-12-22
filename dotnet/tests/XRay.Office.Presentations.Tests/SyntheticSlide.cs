using System.Globalization;
using System.IO.Compression;
using System.Text;
using XRay.Office.Core;
using XRay.Office.Core.Documents;
using XRay.Office.Core.Graphics;
using XRay.Office.Presentations.Layout;

namespace XRay.Office.Presentations.Tests;

/// <summary>
/// A one-slide PresentationML package written from its slide's shape tree, for a test whose
/// subject is a few attributes rather than a document.
/// </summary>
/// <remarks>
/// The slide is 720 by 540 points with a blank layout, a master stating nothing but what the test
/// gives it and a theme of ten plain colours, so a number a test reads off the page came from
/// the markup in the test.
/// </remarks>
internal static class SyntheticSlide
{
    private const string Main = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Package = "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string Namespaces =
        $"xmlns:p=\"{Main}\" xmlns:a=\"{Drawing}\" xmlns:r=\"{Office}\"";

    private const string EmptyTree =
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>";

    /// <summary>A length in points as the English Metric Units an attribute states.</summary>
    public static string Emu(double points)
        => ((long)Math.Round(points * 12700)).ToString(CultureInfo.InvariantCulture);

    /// <summary>An <c>a:xfrm</c> at a rectangle in points, with whatever attributes a test adds.</summary>
    public static string Transform(
        double x, double y, double width, double height, string attributes = "")
        => $"<a:xfrm {attributes}><a:off x=\"{Emu(x)}\" y=\"{Emu(y)}\"/>"
           + $"<a:ext cx=\"{Emu(width)}\" cy=\"{Emu(height)}\"/></a:xfrm>";

    /// <summary>A shape: its transform and properties, and a text body when it has one.</summary>
    public static string Shape(string transform, string properties = "", string text = "", string preset = "rect")
        => "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"s\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>"
           + transform + $"<a:prstGeom prst=\"{preset}\"><a:avLst/></a:prstGeom>{properties}</p:spPr>{text}</p:sp>";

    /// <summary>A body with no insets holding these paragraphs.</summary>
    public static string Body(string paragraphs, string bodyProperties = "")
        => $"<p:txBody><a:bodyPr lIns=\"0\" tIns=\"0\" rIns=\"0\" bIns=\"0\" {bodyProperties}/><a:lstStyle/>{paragraphs}</p:txBody>";

    /// <summary>A picture naming the package's one image, <c>rId2</c>.</summary>
    public static string Picture(string transform, string blipFill = "<a:stretch><a:fillRect/></a:stretch>", string effects = "")
        => "<p:pic><p:nvPicPr><p:cNvPr id=\"3\" name=\"pic\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>"
           + $"<p:blipFill><a:blip r:embed=\"rId2\">{effects}</a:blip>{blipFill}</p:blipFill><p:spPr>{transform}"
           + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>";

    /// <summary>The package's bytes.</summary>
    /// <param name="shapes">The slide's shapes.</param>
    /// <param name="masterStyles">The master's <c>p:txStyles</c> content, when a test is about it.</param>
    /// <param name="image">The image <c>rId2</c> names, and its extension.</param>
    /// <param name="extension">The image's extension, which decides its content type.</param>
    /// <param name="parts">Further parts by name, for what a slide refers to.</param>
    /// <param name="relationships">Further relationships of the slide.</param>
    public static byte[] Write(
        string shapes, string masterStyles = "", byte[]? image = null, string extension = "png",
        IReadOnlyDictionary<string, string>? parts = null, string relationships = "")
    {
        using MemoryStream stream = new();
        using (ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Text(zip, "[Content_Types].xml",
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
                + $"<Default Extension=\"{extension}\" ContentType=\"image/{extension}\"/>"
                + Override("presentation", "presentation.main") + Override("slides/slide1", "slide")
                + Override("slideLayouts/slideLayout1", "slideLayout")
                + Override("slideMasters/slideMaster1", "slideMaster")
                + "<Override PartName=\"/ppt/theme/theme1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.theme+xml\"/>"
                + "</Types>");
            Text(zip, "_rels/.rels", Relationships(Relationship("rId1", "officeDocument", "ppt/presentation.xml")));
            Text(zip, "ppt/presentation.xml",
                $"<p:presentation {Namespaces}><p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>"
                + "<p:sldIdLst><p:sldId id=\"256\" r:id=\"rId2\"/></p:sldIdLst>"
                + $"<p:sldSz cx=\"{Emu(720)}\" cy=\"{Emu(540)}\"/><p:notesSz cx=\"{Emu(540)}\" cy=\"{Emu(720)}\"/></p:presentation>");
            Text(zip, "ppt/_rels/presentation.xml.rels", Relationships(
                Relationship("rId1", "slideMaster", "slideMasters/slideMaster1.xml")
                + Relationship("rId2", "slide", "slides/slide1.xml")));
            Text(zip, "ppt/slides/slide1.xml",
                $"<p:sld {Namespaces}><p:cSld><p:spTree>{EmptyTree}{shapes}</p:spTree></p:cSld></p:sld>");
            Text(zip, "ppt/slides/_rels/slide1.xml.rels", Relationships(
                Relationship("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml")
                + (image is null ? "" : Relationship("rId2", "image", $"../media/image1.{extension}"))
                + relationships));
            Text(zip, "ppt/slideLayouts/slideLayout1.xml",
                $"<p:sldLayout {Namespaces} type=\"blank\"><p:cSld name=\"Blank\"><p:spTree>{EmptyTree}</p:spTree></p:cSld></p:sldLayout>");
            Text(zip, "ppt/slideLayouts/_rels/slideLayout1.xml.rels",
                Relationships(Relationship("rId1", "slideMaster", "../slideMasters/slideMaster1.xml")));
            Text(zip, "ppt/slideMasters/slideMaster1.xml",
                $"<p:sldMaster {Namespaces}><p:cSld><p:spTree>{EmptyTree}</p:spTree></p:cSld>"
                + "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\""
                + " accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>"
                + "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/></p:sldLayoutIdLst>"
                + $"<p:txStyles>{masterStyles}</p:txStyles></p:sldMaster>");
            Text(zip, "ppt/slideMasters/_rels/slideMaster1.xml.rels", Relationships(
                Relationship("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml")
                + Relationship("rId2", "theme", "../theme/theme1.xml")));
            Text(zip, "ppt/theme/theme1.xml", Theme());

            if (image is not null)
            {
                using Stream entry = zip.CreateEntry($"ppt/media/image1.{extension}").Open();
                entry.Write(image);
            }

            foreach ((string name, string content) in parts ?? new Dictionary<string, string>())
            {
                Text(zip, name, content);
            }
        }

        return stream.ToArray();
    }

    /// <summary>The slide laid out.</summary>
    public static LaidOutSlide LayOut(
        string shapes, string masterStyles = "", byte[]? image = null, string extension = "png",
        IReadOnlyDictionary<string, string>? parts = null, string relationships = "")
    {
        using IDocument document = new PresentationReader().Read(DocumentSource.FromBytes(
            Write(shapes, masterStyles, image, extension, parts, relationships), "synthetic.pptx"));

        return ((SlidePages)((IPaginatedDocument)document).Layout()).Slides[0];
    }

    /// <summary>A relationship to another part of the package.</summary>
    public static string Relationship(string id, string kind, string target)
        => $"<Relationship Id=\"{id}\" Type=\"{Office}/{kind}\" Target=\"{target}\"/>";

    /// <summary>A two by two PNG whose pixels are red, green, blue and yellow, in reading order.</summary>
    public static byte[] FourColours { get; } = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAIAAAD91JpzAAAAFklEQVR4nGP4z8DA0MDAwMDw//9/BgAaeAR9SCTsFgAAAABJRU5ErkJggg==");

    private static string Relationships(string entries)
        => $"<Relationships xmlns=\"{Package}\">{entries}</Relationships>";

    private static string Override(string part, string kind)
        => $"<Override PartName=\"/ppt/{part}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.{kind}+xml\"/>";

    private static string Theme()
    {
        string colours = string.Concat(new[]
            {
                ("dk1", "000000"), ("lt1", "FFFFFF"), ("dk2", "1F497D"), ("lt2", "EEECE1"),
                ("accent1", "4F81BD"), ("accent2", "C0504D"), ("accent3", "9BBB59"), ("accent4", "8064A2"),
                ("accent5", "4BACC6"), ("accent6", "F79646"), ("hlink", "0000FF"), ("folHlink", "800080"),
            }
            .Select(entry => $"<a:{entry.Item1}><a:srgbClr val=\"{entry.Item2}\"/></a:{entry.Item1}>"));
        const string Fill = "<a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>";
        const string Font = "<a:latin typeface=\"Liberation Sans\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/>";

        return $"<a:theme xmlns:a=\"{Drawing}\" name=\"t\"><a:themeElements><a:clrScheme name=\"t\">{colours}</a:clrScheme>"
            + $"<a:fontScheme name=\"t\"><a:majorFont>{Font}</a:majorFont><a:minorFont>{Font}</a:minorFont></a:fontScheme>"
            + $"<a:fmtScheme name=\"t\"><a:fillStyleLst>{Fill}{Fill}{Fill}</a:fillStyleLst>"
            + $"<a:lnStyleLst><a:ln w=\"9525\">{Fill}</a:ln><a:ln w=\"25400\">{Fill}</a:ln><a:ln w=\"38100\">{Fill}</a:ln></a:lnStyleLst>"
            + "<a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle>"
            + $"<a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst><a:bgFillStyleLst>{Fill}{Fill}{Fill}</a:bgFillStyleLst>"
            + "</a:fmtScheme></a:themeElements></a:theme>";
    }

    private static void Text(ZipArchive zip, string name, string content)
    {
        using Stream entry = zip.CreateEntry(name).Open();
        entry.Write(Encoding.UTF8.GetBytes(content));
    }
}
