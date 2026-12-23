using System.IO.Compression;
using System.Text;
using Shouldly;
using XRay.Office.Core.Documents;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>Tests the company a document records, which OOXML keeps in its extended properties and RTF in its info group.</summary>
public class CompanyMetadataTests
{
    [Fact]
    public void ADocxStatesItInItsExtendedProperties()
    {
        using MemoryStream package = MiniDocx.Build("<w:p/>");
        using (ZipArchive archive = new(package, ZipArchiveMode.Update, leaveOpen: true))
        using (StreamWriter part = new(archive.CreateEntry("docProps/app.xml").Open()))
        {
            part.Write("""
                <Properties xmlns="http://schemas.openxmlformats.org/officeDocument/2006/extended-properties"><Company>Acme Ltd</Company></Properties>
                """);
        }
        package.Position = 0;

        Company(package, "company.docx").ShouldBe("Acme Ltd");
    }

    [Fact]
    public void AnRtfStatesItInItsInfoGroup()
        => Company(new MemoryStream(Encoding.ASCII.GetBytes(@"{\rtf1\ansi{\info{\company Acme Ltd}}Text\par}")), "company.rtf")
          .ShouldBe("Acme Ltd");

    private static string? Company(Stream stream, string name)
    {
        using DocumentSource source = DocumentSource.FromStream(stream, name);
        using IDocument document = new WordProcessingReader().Read(source);
        return document.Metadata.Company;
    }
}
