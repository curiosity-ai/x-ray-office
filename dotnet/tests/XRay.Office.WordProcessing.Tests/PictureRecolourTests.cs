using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using XRay.Office.Core.Graphics;
using XRay.Office.WordProcessing.Ooxml;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>A picture's duotone and brightness, which were parsed and then dropped (words-16).</summary>
public sealed class PictureRecolourTests
{
    private const string Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    [Fact]
    public void ADuotoneTakesItsColoursFromTheTheme()
    {
        RasterImage picture = Read(
            """<a:duotone><a:schemeClr val="accent5"/><a:prstClr val="white"/></a:duotone>""");

        picture.Duotone.ShouldBe(new DuotoneRecolour(Colour.FromRgb(0x5B9BD5), Colour.White));
    }

    [Fact]
    public void ABrightnessIsKept()
        => Read("""<a:lum bright="20000" contrast="-10000"/>""").Luminance.ShouldBe(new LuminanceRecolour(20, -10));

    [Fact]
    public void AnOrdinaryPictureIsNotRecoloured()
    {
        RasterImage picture = Read("");

        picture.Duotone.ShouldBeNull();
        picture.Luminance.ShouldBeNull();
        picture.Knockout.ShouldBeNull();
    }

    private static RasterImage Read(string effects)
    {
        using MemoryStream stream = new();
        using (ZipArchive archive = new(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "[Content_Types].xml", """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                <Default Extension="png" ContentType="image/png"/>
                <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
                <Override PartName="/word/theme/theme1.xml" ContentType="application/vnd.openxmlformats-officedocument.theme+xml"/>
                </Types>
                """);
            Add(archive, "_rels/.rels", Relationships(("rId1", "officeDocument", "word/document.xml")));
            Add(archive, "word/_rels/document.xml.rels", Relationships(
                ("rId1", "theme", "theme/theme1.xml"), ("rId2", "image", "media/image1.png")));
            Add(archive, "word/document.xml",
                """<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p/></w:body></w:document>""");
            Add(archive, "word/theme/theme1.xml", $"""
                <a:theme xmlns:a="{A}" name="t"><a:themeElements><a:clrScheme name="t">
                <a:accent5><a:srgbClr val="5B9BD5"/></a:accent5></a:clrScheme></a:themeElements></a:theme>
                """);

            // Only the first bytes are looked at here: nothing on this path decodes a picture.
            using Stream png = archive.CreateEntry("word/media/image1.png").Open();
            png.Write([0x89, .. "PNG\r\n"u8, 0x1A, 0x0A, 0, 0, 0, 13, .. "IHDR"u8, 0, 0, 0, 1, 0, 0, 0, 1, 8, 2, 0, 0, 0, 0, 0, 0, 0]);
        }

        stream.Position = 0;
        using DocxFile file = DocxFile.Open(stream);

        return new DocxPictures(file, null).Read(XElement.Parse(
            $"""
            <pic:pic xmlns:pic="http://schemas.openxmlformats.org/drawingml/2006/picture" xmlns:a="{A}" xmlns:r="{Rel}">
              <pic:blipFill><a:blip r:embed="rId2">{effects}</a:blip><a:stretch/></pic:blipFill></pic:pic>
            """)).Raster.ShouldNotBeNull();
    }

    private static string Relationships(params (string Id, string Kind, string Target)[] all)
        => """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">"""
           + string.Concat(all.Select(
               one => $"""<Relationship Id="{one.Id}" Type="{Rel}/{one.Kind}" Target="{one.Target}"/>"""))
           + "</Relationships>";

    private static void Add(ZipArchive archive, string name, string content)
    {
        using Stream entry = archive.CreateEntry(name).Open();
        entry.Write(Encoding.UTF8.GetBytes(content));
    }
}
