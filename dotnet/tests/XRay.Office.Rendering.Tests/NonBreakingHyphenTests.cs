using XRay.Office.Core.Documents;
using XRay.Office.Rendering.Pdf;
using XRay.Office.WordProcessing;
using Shouldly;
using Xunit;

namespace XRay.Office.Rendering.Tests;

public class NonBreakingHyphenTests
{
    /// <summary>
    /// U+2011 is drawn as the hyphen of the text's own face and is one in the PDF's text, so that a search
    /// for <c>A340-500</c> finds it.
    /// </summary>
    [Fact]
    public void IsAnOrdinaryHyphenInThePdf()
    {
        const string Fonts = "<w:rPr><w:rFonts w:ascii=\"Liberation Serif\" w:hAnsi=\"Liberation Serif\"/></w:rPr>";
        byte[] docx = GeneratedDocuments.DocxFromBody(
            $"<w:p><w:r>{Fonts}<w:t>A340‑500</w:t></w:r></w:p>"
            + $"<w:p><w:r>{Fonts}<w:t>A340</w:t><w:noBreakHyphen/><w:t>600</w:t></w:r></w:p>",
            null);

        using IDocument document = new WordProcessingReader().Read(DocumentSource.FromBytes(docx, "probe.docx"));
        using MemoryStream output = new();
        new PdfRenderer().RenderDocument((IPaginatedDocument)document, output);

        PdfFile pdf = PdfFile.Parse(output.ToArray());
        pdf.FontCount().ShouldBe(1);
        pdf.ToUnicode("F1").Values.ShouldContain("-");
        pdf.ToUnicode("F1").Values.ShouldNotContain("‑");
    }
}
