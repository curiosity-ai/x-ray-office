using XRay.Office.Core.Documents;
using XRay.Office.Rendering.Pdf;
using XRay.Office.TestKit;
using XRay.Office.TestKit.LibreOffice;
using Shouldly;

namespace XRay.Office.Fidelity.Tests;

/// <summary>
/// Compares an OpenDocument drawing with LibreOffice's own PDF of it: every word, and every line of
/// one straight piece.
/// </summary>
/// <remarks>
/// Both files are hand-written, because a drawing LibreOffice has saved states the path of every
/// connector and the settled size of every shape, and so tests neither the routing nor the growing.
/// </remarks>
public sealed class OdgDrawingComparisonTests : IDisposable
{
    private const double TolerancePoints = 0.8;

    private readonly LibreOfficeRunner _libreOffice = new();
    private readonly string _workDirectory =
        Directory.CreateTempSubdirectory("xray-office-odg").FullName;

    public void Dispose()
    {
        _libreOffice.Dispose();
        try
        {
            Directory.Delete(_workDirectory, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is not worth failing a test over.
        }
    }

    [Theory]
    [InlineData("odg-connectors.fodg")]
    [InlineData("odg-text-and-fills.fodg")]
    [InlineData("drawing-odg.odg")]
    public void EveryWordIsWhereLibreOfficeDrawsIt(string name)
    {
        Assert.SkipUnless(LibreOfficeRunner.IsAvailable, LibreOfficeRunner.UnavailableReason);
        Assert.SkipUnless(PdfWords.IsAvailable, "pdftotext is not available; install poppler-utils");

        string path = Corpus.Require(name);

        List<PdfWord> ours = Sorted(PdfWords.Read(Ours(path)));
        List<PdfWord> theirs = Sorted(PdfWords.Read(_libreOffice.ConvertToPdf(path, _workDirectory)));

        ours.Select(word => word.Text).ShouldBe(theirs.Select(word => word.Text));
        for (int i = 0; i < theirs.Count; i++)
        {
            ours[i].Left.ShouldBe(theirs[i].Left, TolerancePoints, $"{theirs[i].Text}: left");
            ours[i].Top.ShouldBe(theirs[i].Top, TolerancePoints, $"{theirs[i].Text}: top");
        }
    }

    /// <summary>The routes LibreOffice picks, compared by where every stroke starts and ends.</summary>
    [Fact]
    public void ConnectorsTakeTheWayLibreOfficeTakes()
    {
        Assert.SkipUnless(LibreOfficeRunner.IsAvailable, LibreOfficeRunner.UnavailableReason);

        string path = Corpus.Require("odg-connectors.fodg");
        List<PdfStroke> ours = PdfStrokes.Read(Ours(path));
        List<PdfStroke> theirs = PdfStrokes.Read(_libreOffice.ConvertToPdf(path, _workDirectory));
        Assert.SkipWhen(theirs.Count == 0, "pdftotext is not available; install poppler-utils");

        foreach (PdfStroke reference in theirs)
        {
            ours.Any(mine => Near(mine.FromX, reference.FromX) && Near(mine.FromY, reference.FromY)
                        && Near(mine.ToX, reference.ToX) && Near(mine.ToY, reference.ToY))
                .ShouldBeTrue($"{reference.FromX:F1},{reference.FromY:F1} to {reference.ToX:F1},{reference.ToY:F1}");
        }

        static bool Near(double a, double b) => Math.Abs(a - b) <= TolerancePoints;
    }

    private static List<PdfWord> Sorted(List<PdfWord> words)
        // The word that runs along a slanted line is cut into pieces by pdftotext, elsewhere in each
        // file.
        => [.. words.Where(word => !"slope".Contains(word.Text, StringComparison.Ordinal))
            .OrderBy(word => word.Text, StringComparer.Ordinal)
            .ThenBy(word => Math.Round(word.Top)).ThenBy(word => word.Left)];

    private string Ours(string documentPath)
    {
        string destination = Path.Combine(
            _workDirectory, $"{Path.GetFileNameWithoutExtension(documentPath)}-xray-office.pdf");

        using IDocument document = OfficeDocument.Open(documentPath);
        IPageSequence pages = ((IPaginatedDocument)document).Layout();
        using FileStream output = File.Create(destination);
        new PdfRenderer(new PdfRenderOptions()).Render(pages, output);
        return destination;
    }
}
