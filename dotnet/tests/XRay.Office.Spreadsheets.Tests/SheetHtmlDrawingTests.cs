using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Shouldly;
using XRay.Office.Core.Documents;
using XRay.Office.Spreadsheets.Html;
using XRay.Office.Spreadsheets.Layout;
using XRay.Office.TestKit;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>Tests what a sheet's HTML holds for a browser: its drawings, and no data only a spreadsheet program reads.</summary>
public sealed class SheetHtmlDrawingTests
{
    [Fact]
    public void AChartIsAPictureInTheCellItIsAnchoredIn()
    {
        List<IPage> drawn = [];
        string html = Html("sheet-chart-auto-line.xlsx", new SheetHtmlOptions { DrawingSource = page => Take(drawn, page) });

        IPage chart = drawn.ShouldHaveSingleItem();
        chart.Size.Width.Points.ShouldBeGreaterThan(50);

        Match image = Regex.Match(html, "<td[^>]*position:relative[^>]*><img src=\"picture-1\"[^>]*width:(\\d+)px");
        image.Success.ShouldBeTrue();
        double.Parse(image.Groups[1].Value, CultureInfo.InvariantCulture).ShouldBe(chart.Size.Width.Inches * 96, 1);
    }

    /// <summary>A sheet of nothing but a chart has no used cells, and is written all the same.</summary>
    [Fact]
    public void ASheetOfOnlyAChartIsWritten()
        => Html("sheet-chart-only-page.fods", new SheetHtmlOptions { DrawingSource = static _ => "chart" }).ShouldContain("<img src=\"chart\"");

    [Fact]
    public void NoDrawingIsWrittenUnlessAskedFor()
        => Html("sheet-chart-auto-line.xlsx").ShouldNotContain("<img");

    [Fact]
    public void ADrawingTheCallerRefusesIsLeftOut()
        => Html("sheet-chart-auto-line.xlsx", new SheetHtmlOptions { DrawingSource = static _ => null }).ShouldNotContain("<img");

    [Fact]
    public void WithoutImportDataTheCellsReadTheSame()
    {
        string full = Html("sheet-xlsx.xlsx");
        string plain = Html("sheet-xlsx.xlsx", new SheetHtmlOptions { WriteImportData = false });

        plain.ShouldNotContain("sdval");
        plain.ShouldNotContain("sdnum");
        plain.ShouldNotContain("data-sheets");
        plain.Length.ShouldBeLessThan(full.Length);
        Text(plain).ShouldBe(Text(full));
    }

    [Fact]
    public void ABorderStyleIsStatedOnceWithoutImportData()
    {
        string html = Html("sheet-decor-xlsx.xlsx", new SheetHtmlOptions { WriteImportData = false });

        html.ShouldNotContain("style=\"border");
        string name = Regex.Match(html, "<td class=(\\S+)").Groups[1].Value;
        Regex.Count(html, $"\\.{Regex.Escape(name)} \\{{ border-").ShouldBe(1);
    }

    [Fact]
    public void GridLinesAreOneRuleOfTheHead()
    {
        Html("sheet-xlsx.xlsx", new SheetHtmlOptions { ShowGridLines = true }).ShouldContain("border-collapse:collapse");
        Html("sheet-xlsx.xlsx").ShouldNotContain("border-collapse:collapse");
    }

    [Theory]
    [InlineData("sheet-chart-auto-line.xlsx")]
    [InlineData("sheet-xlsx.xlsx")]
    public void ASheetScrollsInsideTheWindowWhenAsked(string fixture)
    {
        string html = Html(fixture, new SheetHtmlOptions { FillWindow = true, Navigation = SheetHtmlNavigation.Tabs });

        html.ShouldContain("html, body { height:100%; margin:0; overflow:hidden; }");
        Regex.Count(html, "<div").ShouldBe(Regex.Count(html, "</div>"));
        (html.Contains("<div class=\"sheet-window\">") ^ html.Contains("<div class=\"sheet-tabs\"")).ShouldBeTrue();
    }

    /// <summary>A title in a narrow column runs over the empty cells beside it, and stops at one that is not empty.</summary>
    [Fact]
    public void TextRunsOverEmptyCellsOnly()
    {
        byte[] sheet = """
            <office:document xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0" xmlns:table="urn:oasis:names:tc:opendocument:xmlns:table:1.0" xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0" office:version="1.3" office:mimetype="application/vnd.oasis.opendocument.spreadsheet"><office:body><office:spreadsheet><table:table table:name="S">
            <table:table-row><table:table-cell office:value-type="string"><text:p>A title much longer than its own column</text:p></table:table-cell><table:table-cell/><table:table-cell office:value-type="string"><text:p>x</text:p></table:table-cell></table:table-row>
            <table:table-row><table:table-cell office:value-type="string"><text:p>A title much longer than its own column</text:p></table:table-cell><table:table-cell office:value-type="string"><text:p>x</text:p></table:table-cell><table:table-cell/></table:table-row>
            </table:table></office:spreadsheet></office:body></office:document>
            """u8.ToArray();
        using IPaginatedDocument document = (IPaginatedDocument)OfficeDocument.Open(DocumentSource.FromBytes(sheet, "s.fods"));
        MemoryStream output = new();
        SheetHtmlWriter.Write((SpreadsheetPages)document.Layout(), output, new SheetHtmlOptions { FillWindow = true });

        int[] widths = [.. Regex.Matches(Encoding.UTF8.GetString(output.ToArray()), "<div style=\"width:(\\d+)px\">A title")
            .Select(static match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))];

        widths.Length.ShouldBe(2);
        Math.Abs(widths[0] - widths[1] * 2).ShouldBeLessThanOrEqualTo(1);
    }

    private static string Take(List<IPage> pages, IPage page)
    {
        pages.Add(page);
        return $"picture-{pages.Count}";
    }

    private static string Text(string html)
        => Regex.Replace(html[html.IndexOf("<body>", StringComparison.Ordinal)..], "<style.*?</style>\\n|<[^>]+>", string.Empty, RegexOptions.Singleline);

    private static string Html(string fixture, SheetHtmlOptions? options = null)
    {
        using IPaginatedDocument document = (IPaginatedDocument)OfficeDocument.Open(Corpus.Require(fixture));

        MemoryStream output = new();
        SheetHtmlWriter.Write((SpreadsheetPages)document.Layout(), output, options);

        return Encoding.UTF8.GetString(output.ToArray());
    }
}
