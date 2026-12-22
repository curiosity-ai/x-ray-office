using XRay.Office.Core.Documents;
using XRay.Office.Core.Extraction;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A formula's characters are extracted where it stands in the sentence, in the order they are drawn.
/// </summary>
/// <remarks>
/// LibreOffice's own text export drops a formula, being an embedded object to it, so this is not a comparison
/// with the reference: the rule is that extraction holds what the page shows.
/// </remarks>
public sealed class FormulaExtractionTests
{
    [Fact]
    public void AFormulaIsReadInPlace()
    {
        ContentParagraph paragraph = Read(
            """
            <w:r><w:t xml:space="preserve">see </w:t></w:r><m:oMath>
            <m:sSup><m:e><m:r><m:t>x</m:t></m:r></m:e><m:sup><m:r><m:t>2</m:t></m:r></m:sup></m:sSup>
            <m:r><m:t>=</m:t></m:r>
            <m:f><m:num><m:r><m:t>a</m:t></m:r></m:num><m:den><m:r><m:t>b</m:t></m:r></m:den></m:f>
            </m:oMath><w:r><w:t xml:space="preserve"> here</w:t></w:r>
            """);

        paragraph.GetText().TrimEnd('\n').ShouldBe("see x2=a/b here");
        paragraph.Children.OfType<ContentRun>().Single(run => run.Text == "2")
            .Emphasis.ShouldBe(RunEmphasis.Superscript);
    }

    [Fact]
    public void ADisplayedFormulaIsReadToo()
        => Read(
                """
                <m:oMathPara><m:oMath><m:rad><m:radPr><m:degHide m:val="1"/></m:radPr><m:deg/>
                <m:e><m:r><m:t>y</m:t></m:r></m:e></m:rad></m:oMath></m:oMathPara>
                """)
            .GetText().TrimEnd('\n').ShouldBe("√y");

    private static ContentParagraph Read(string content)
    {
        using MemoryStream package = MiniDocx.Build(
            $"<w:p xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\">{content}</w:p>");
        using DocumentSource source = DocumentSource.FromStream(package, "formula.docx");
        using IDocument document = new WordProcessingReader().Read(source);

        return document.Content.Children.OfType<ContentSection>().First().Children.OfType<ContentParagraph>().First();
    }
}
