using System.Xml.Linq;
using XRay.Office.OpenDocument;
using XRay.Office.OpenDocument.Styles;

namespace XRay.Office.WordProcessing.OpenDocument;

/// <summary>
/// The paragraph styles Writer has whether or not a document defines them.
/// </summary>
/// <remarks>
/// A paragraph may name a style its file does not define — a converter writes
/// <c>text:style-name="Title"</c> and leaves the look to the application — and Writer then finds the
/// one in its own pool. The values are <c>DocumentStylePoolManager.cxx</c>'s
/// (<c>sw/source/core/doc</c>), for the styles such a file can be expected to name.
/// </remarks>
internal static class WriterPoolStyles
{
    private const string Definitions = """
        <office:styles xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                       xmlns:style="urn:oasis:names:tc:opendocument:xmlns:style:1.0"
                       xmlns:fo="urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0">
          <style:style style:name="Text_20_body" style:family="paragraph" style:parent-style-name="Standard">
            <style:paragraph-properties fo:margin-top="0pt" fo:margin-bottom="7pt" fo:line-height="115%"/>
          </style:style>
          <style:style style:name="Heading" style:family="paragraph" style:parent-style-name="Standard">
            <style:paragraph-properties fo:margin-top="12pt" fo:margin-bottom="6pt" fo:keep-with-next="always"/>
            <style:text-properties fo:font-family="'Liberation Sans'" style:font-family-generic="swiss" fo:font-size="14pt"/>
          </style:style>
          <style:style style:name="Title" style:family="paragraph" style:parent-style-name="Heading">
            <style:paragraph-properties fo:text-align="center"/>
            <style:text-properties fo:font-size="28pt" fo:font-weight="bold"/>
          </style:style>
          <style:style style:name="Subtitle" style:family="paragraph" style:parent-style-name="Heading">
            <style:paragraph-properties fo:margin-top="3pt" fo:margin-bottom="6pt" fo:text-align="center"/>
            <style:text-properties fo:font-size="18pt"/>
          </style:style>
          <style:style style:name="Heading_20_1" style:family="paragraph" style:parent-style-name="Heading">
            <style:paragraph-properties fo:margin-top="12pt" fo:margin-bottom="6pt"/>
            <style:text-properties fo:font-size="18pt" fo:font-weight="bold"/>
          </style:style>
          <style:style style:name="Heading_20_2" style:family="paragraph" style:parent-style-name="Heading">
            <style:paragraph-properties fo:margin-top="10pt" fo:margin-bottom="6pt"/>
            <style:text-properties fo:font-size="16pt" fo:font-weight="bold"/>
          </style:style>
          <style:style style:name="Heading_20_3" style:family="paragraph" style:parent-style-name="Heading">
            <style:paragraph-properties fo:margin-top="7pt" fo:margin-bottom="6pt"/>
            <style:text-properties fo:font-size="14pt" fo:font-weight="bold"/>
          </style:style>
        </office:styles>
        """;

    /// <summary>Adds the ones the document does not define itself.</summary>
    public static void AddMissing(OdfStyles styles)
    {
        XElement pool = XElement.Parse(Definitions);
        XName name = XName.Get("name", OdfNamespaces.Style);

        foreach (XElement style in pool.Elements().ToList())
        {
            if (styles.FindNamed(style.Attribute(name)?.Value, OdfStyleFamily.Paragraph) is not null) style.Remove();
        }

        styles.AddContainer(pool);
    }
}
