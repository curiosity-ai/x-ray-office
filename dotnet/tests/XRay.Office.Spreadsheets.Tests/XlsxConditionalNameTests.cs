using Shouldly;
using XRay.Office.Spreadsheets.Layout;

namespace XRay.Office.Spreadsheets.Tests;

/// <summary>The defined names and the other sheets a conditional format's formula may use.</summary>
public class XlsxConditionalNameTests
{
    private const string Styles =
        "<fonts count=\"1\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>"
        + "<fills count=\"1\"><fill><patternFill patternType=\"none\"/></fill></fills>"
        + "<borders count=\"1\"><border/></borders>"
        + "<cellXfs count=\"1\"><xf fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellXfs>"
        + "<dxfs count=\"1\"><dxf><fill><patternFill><bgColor rgb=\"FFAABBCC\"/></patternFill></fill>"
        + "<border><bottom style=\"thin\"><color rgb=\"FF112233\"/></bottom></border></dxf></dxfs>";

    private static IReadOnlyList<SheetLayout> Read(string names, string rule)
    {
        const string data = "<sheetData><row r=\"1\"><c r=\"A1\"><v>1</v></c><c r=\"B1\"><v>3</v></c></row>"
                            + "<row r=\"2\"><c r=\"A2\"><v>5</v></c></row></sheetData>";
        string body = data + $"<conditionalFormatting sqref=\"A1:A2\">{rule}</conditionalFormatting>";

        return new SyntheticWorkbook { Styles = Styles, Names = names }
            .Sheet("First", body)
            .Sheet("It's second", body.Replace("<v>3</v>", "<v>0</v>", StringComparison.Ordinal))
            .Read().Sheets;
    }

    private static bool[] Painted(SheetLayout sheet)
        => [sheet.Formatting.At(0, 0).Background is not null, sheet.Formatting.At(1, 0).Background is not null];

    private static string Expression(string formula)
        => $"<cfRule type=\"expression\" dxfId=\"0\" priority=\"1\"><formula>{formula}</formula></cfRule>";

    [Fact]
    public void ASheetsOwnNameIsReadOnThatSheetAndHidesTheWorkbooks()
    {
        IReadOnlyList<SheetLayout> sheets = Read(
            "<definedName name=\"limit\">10</definedName>"
            + "<definedName name=\"limit\" localSheetId=\"0\">2</definedName>"
            + "<definedName name=\"other\" localSheetId=\"1\">2</definedName>",
            Expression("A1&gt;limit"));

        Painted(sheets[0]).ShouldBe([false, true]);
        Painted(sheets[1]).ShouldBe([false, false]);

        // Another sheet's own name is no name here.
        Painted(Read("<definedName name=\"other\" localSheetId=\"1\">2</definedName>",
            Expression("A1&gt;other"))[0]).ShouldBe([false, false]);
    }

    [Fact]
    public void ANameMayPointAtAnotherSheet()
    {
        IReadOnlyList<SheetLayout> sheets = Read(
            "<definedName name=\"limit\">First!$B$1</definedName>", Expression("A1&gt;limit"));

        Painted(sheets[0]).ShouldBe([false, true]);
        Painted(sheets[1]).ShouldBe([false, true]);

        Painted(Read(string.Empty, Expression("A1&gt;'It''s second'!$B$1"))[0]).ShouldBe([true, true]);
        Painted(Read(string.Empty, Expression("A1&gt;Nowhere!$B$1"))[0]).ShouldBe([false, false]);
    }

    [Fact]
    public void ACellIsOperandMayBeAName()
        => Painted(Read(
            "<definedName name=\"limit\">First!$B$1</definedName>",
            "<cfRule type=\"cellIs\" operator=\"greaterThan\" dxfId=\"0\" priority=\"1\"><formula>limit</formula></cfRule>")[0])
            .ShouldBe([false, true]);

    [Fact]
    public void ARulesEdgesAreDrawnWhereItHolds()
    {
        SheetLayout sheet = Read(string.Empty, Expression("A1&gt;2"))[0];

        sheet.Formatting.At(0, 0).Borders.Bottom.IsNone.ShouldBeTrue();
        sheet.Formatting.At(1, 0).Borders.Bottom.IsNone.ShouldBeFalse();
    }

    [Fact]
    public void ANameThatGrowsWithoutEndIsRefusedRatherThanExpanded()
    {
        // Each name uses the next one twice, sixteen deep and wider than any rule can need.
        System.Text.StringBuilder names = new();
        for (int at = 0; at < 15; at++)
        {
            names.Append(System.Globalization.CultureInfo.InvariantCulture,
                $"<definedName name=\"n_{at}\">n_{at + 1}+n_{at + 1}+n_{at + 1}+n_{at + 1}</definedName>");
        }

        names.Append("<definedName name=\"n_15\">1</definedName>");

        Painted(Read(names.ToString(), Expression("A1&gt;n_0"))[0]).ShouldBe([false, false]);
        Painted(Read(string.Empty, Expression(new string('(', 200_000) + "1"))[0]).ShouldBe([false, false]);
        Painted(Read(string.Empty, Expression(new string('-', 200_000) + "1"))[0]).ShouldBe([false, false]);
    }

    /// <summary>A long chain, and names that nest inside names: neither may use up a small stack.</summary>
    [Fact]
    public void ADeepRuleDoesNotOverflowTheStack()
    {
        string brackets = new('(', 120);
        string names = string.Concat(Enumerable.Range(0, 15).Select(at =>
            $"<definedName name=\"deep_{at}\">{brackets}{(at == 14 ? "1" : $"deep_{at + 1}")}{new string(')', 120)}</definedName>"));

        Exception? thrown = null;
        Thread thread = new(
            () => thrown = Record.Exception(() =>
            {
                Read("", Expression("1" + string.Concat(Enumerable.Repeat("+1", 2000))));
                Read(names, Expression("A1&gt;deep_0"));
            }),
            512 * 1024);
        thread.Start();
        thread.Join();

        thrown.ShouldBeNull();
    }

    [Fact]
    public void JoinedTextIsNoLongerThanACellHolds()
    {
        string Doubled(int times) => string.Concat(
            Enumerable.Range(0, times).Select(at => $"<definedName name=\"text_{at}\">text_{at + 1}&amp;text_{at + 1}</definedName>"))
            + $"<definedName name=\"text_{times}\">\"{new string('x', 100)}\"</definedName>";

        Painted(Read(Doubled(4), Expression("LEN(text_0)=1600"))[0]).ShouldBe([true, true]);
        Painted(Read(Doubled(9), Expression("ISERROR(text_0)"))[0]).ShouldBe([true, true]);
    }
}
