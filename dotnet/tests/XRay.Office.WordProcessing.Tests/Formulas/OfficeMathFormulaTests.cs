using System.Xml.Linq;
using XRay.Office.Ooxml.OfficeMath;
using XRay.Office.Vector.Formulas;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests.Formulas;

/// <summary>
/// An <c>m:oMath</c> is read into the formula LibreOffice reads it into.
/// </summary>
/// <remarks>
/// <c>omml-constructs.txt</c> holds one formula per construct Word writes, with the text LibreOffice 26.8.4.1
/// stores as the StarMath annotation of the object it makes of it.
/// </remarks>
public sealed class OfficeMathFormulaTests
{
    private const string Namespaces =
        "xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\" "
        + "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"";

    /// <summary>
    /// The two LibreOffice draws error marks for: an operator Math has no word for, and a separator between
    /// brackets that are not Math's.
    /// </summary>
    private static readonly Dictionary<string, string> Departures = new()
    {
        ["union"] = "oper ⋃ from {i} to {n} {i}",
        ["ang"] = "〈x \"|\" y〉",
    };

    private static readonly Dictionary<string, (string Omml, string Formula)> Constructs =
        File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Formulas", "omml-constructs.txt"))
            .Select(line => line.Split('\t'))
            .ToDictionary(part => part[0], part => (part[1], part[2]));

    public static TheoryData<string> Names => [.. Constructs.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public void AFormulaIsReadAsLibreOfficeReadsIt(string name)
        => OfficeMathFormula.Read(Parse(Constructs[name].Omml))
            .ShouldBe(Departures.GetValueOrDefault(name, Constructs[name].Formula));

    /// <summary>Math marks what it cannot parse with an inverted question mark.</summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void NoConstructLeavesAnErrorMark(string name)
        => FormulaRenderer.Draw(OfficeMathFormula.Read(Parse(Constructs[name].Omml))!)
            .ShouldNotBeNull().Text.ShouldNotContain("¿");

    [Theory]
    [InlineData("⟨", "⟩", "left langle x mline y right rangle")]
    [InlineData("(", "]", "left (x mline y right ]")]
    [InlineData("(", "⌋", "left (x mline y right none ⌋")]
    [InlineData("⌊", ")", "⌊ left none x mline y right )")]
    [InlineData("⌊", "⌋", "⌊x \"|\" y⌋")]
    public void ABracketWithoutAWordOfItsOwnDoesNotLeaveItsPartnerAlone(string opening, string closing, string formula)
    {
        string omml = $"""
            <m:d><m:dPr><m:begChr m:val="{opening}"/><m:endChr m:val="{closing}"/></m:dPr>
            <m:e><m:r><m:t>x</m:t></m:r></m:e><m:e><m:r><m:t>y</m:t></m:r></m:e></m:d>
            """;
        string read = OfficeMathFormula.Read(Parse(omml)).ShouldNotBeNull();
        read.ShouldBe(formula);
        FormulaRenderer.Draw(read)!.Text.ShouldNotContain("¿");
    }

    [Fact]
    public void APhantomIsReadWhenItIsShown()
    {
        OfficeMathFormula.Read(Parse("<m:phant><m:e><m:r><m:t>x</m:t></m:r></m:e></m:phant>")).ShouldBe("x");
        OfficeMathFormula.Read(Parse(
            """<m:phant><m:phantPr><m:show m:val="0"/></m:phantPr><m:e><m:r><m:t>x</m:t></m:r></m:e></m:phant>"""))
            .ShouldBe("");
    }

    [Fact]
    public void ADeepNestIsDeclined()
    {
        XNamespace math = "http://schemas.openxmlformats.org/officeDocument/2006/math";
        XElement inner = new(math + "r", new XElement(math + "t", "x"));
        for (int depth = 0; depth < 5000; depth++) inner = new XElement(math + "rad", new XElement(math + "e", inner));

        OfficeMathFormula.Read(new XElement(math + "oMath", inner)).ShouldBeNull();
    }

    [Fact]
    public void DamagedFormulasAreReadOrDeclined()
    {
        Random random = new(20261222);
        List<string> sources = [.. Constructs.Values.Select(entry => entry.Omml)];

        for (int round = 0; round < 2000; round++)
        {
            XElement formula = Parse(sources[random.Next(sources.Count)]);
            for (int change = 0; change < 3; change++)
            {
                List<XElement> all = [.. formula.Descendants()];
                if (all.Count == 0) break;
                XElement one = all[random.Next(all.Count)];
                switch (random.Next(5))
                {
                    case 0: one.Remove(); break;
                    case 1: one.RemoveNodes(); break;
                    case 2: one.RemoveAttributes(); break;
                    case 3: one.Name = one.Name.Namespace + all[random.Next(all.Count)].Name.LocalName; break;
                    default: all[random.Next(all.Count)].Add(new XElement(one)); break;
                }
            }

            if (OfficeMathFormula.Read(formula) is { } text) FormulaRenderer.Draw(text);
        }
    }

    private static XElement Parse(string content) => XElement.Parse($"<m:oMath {Namespaces}>{content}</m:oMath>");
}
