using XRay.Office.Core.Documents;
using XRay.Office.Core.Extraction;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>A comment on a formula is extracted, though its reference is inside the formula (tdf#170236).</summary>
public sealed class FormulaCommentTests
{
    [Fact]
    public void ACommentReferencedInsideAFormulaIsExtracted()
    {
        using MemoryStream package = MiniDocx.Build(
            """
            <w:p><w:r><w:t>see </w:t></w:r>
            <m:oMath xmlns:m="http://schemas.openxmlformats.org/officeDocument/2006/math">
            <m:r><m:t>x</m:t></m:r><w:r><w:commentReference w:id="7"/></w:r></m:oMath></w:p>
            """,
            comments: """
                      <w:comment w:id="7" w:author="Reader"><w:p><w:r><w:t>Hello World!</w:t></w:r></w:p></w:comment>
                      """);
        using DocumentSource source = DocumentSource.FromStream(package, "comment.docx");
        using IDocument document = new WordProcessingReader().Read(source);

        ContentSection comment = document.Content.Children.OfType<ContentSection>()
            .Single(section => section.Kind == SectionKind.Comment);
        comment.Name.ShouldBe("Reader");
        comment.GetText().Trim().ShouldBe("Hello World!");
    }
}
