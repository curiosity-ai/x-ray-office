using System.Xml.Linq;
using XRay.Office.OpenDocument;
using XRay.Office.TestKit;
using XRay.Office.Vector.Formulas;
using Shouldly;

namespace XRay.Office.OpenDocument.Tests;

/// <summary>MathML is read into the formula language, and laid out as the formula's settings say.</summary>
public sealed class MathMlFormulaTests
{
    private static readonly Dictionary<string, string> Formulas = new()
    {
        ["<mfrac><mrow><mi>a</mi><mo>+</mo><mi>b</mi></mrow><mi>c</mi></mfrac>"] = "{{{a + b}} over {c}}",
        ["<mfrac linethickness=\"0\"><mi>n</mi><mi>k</mi></mfrac>"] = "{binom {n} {k}}",
        ["<mfrac bevelled=\"true\"><mi>n</mi><mi>k</mi></mfrac>"] = "{{n} wideslash {k}}",
        ["<mi>y</mi><mo>=</mo><mo>-</mo><mn>3.5</mn><mi>x</mi>"] = "y \"=\" - \"3.5\" x",
        ["<mi>a</mi><mo>\u2264</mo><mi>sin</mi><mo>\u2061</mo><mi>b</mi>"] = "a <= \"sin\" b",
        ["<mi>a</mi><mo>=</mo>"] = "a \"=\"",
        ["<mi>f</mi><mrow><mo>(</mo><mi>x</mi><mo>)</mo></mrow>"] = "f {left ( x right )}",
        ["<mo>(</mo><mi>x</mi>"] = "\\( x",
        ["<mo>|</mo><mi>x</mi><mo>|</mo>"] = "left lline x right rline",
        ["<munderover><mo>\u2211</mo><mi>i</mi><mi>n</mi></munderover><mi>x</mi>"] = "{sum from {i} to {n} {}} x",
        ["<msubsup><mo>\u222B</mo><mn>0</mn><mn>1</mn></msubsup><mi>x</mi>"] = "{int _ {0} ^ {1} {}} x",
        ["<msub><mi>x</mi><mi>i</mi></msub>"] = "{{x} rsub {i}}",
        ["<msup><mi>x</mi><mn>2</mn></msup>"] = "{{x} rsup {2}}",
        ["<msubsup><mi>x</mi><mi>i</mi><mn>2</mn></msubsup>"] = "{{x} rsub {i} rsup {2}}",
        ["<munder><mi>x</mi><mi>i</mi></munder>"] = "{{x} csub {i}}",
        ["<mover><mi>x</mi><mo>^</mo></mover>"] = "{widehat {x}}",
        ["<mover><mi>x</mi><mo>\u23DE</mo></mover>"] = "{{x} overbrace {}}",
        ["<msqrt><mi>x</mi></msqrt>"] = "sqrt {x}",
        ["<mroot><mi>x</mi><mn>3</mn></mroot>"] = "nroot {3} {x}",
        ["<mmultiscripts><mi>C</mi><mn>1</mn><mn>2</mn><mprescripts/><mn>6</mn><none/></mmultiscripts>"] =
            "{{C} rsub {1 } rsup {2 } lsub {6 }}",
        ["<mtable><mtr><mtd><mi>a</mi></mtd><mtd><mi>b</mi></mtd></mtr><mtr><mtd><mi>c</mi></mtd></mtr></mtable>"] =
            "{matrix {{a} # {b} ## {c} # {}}}",
        ["<mfenced open=\"[\" close=\")\"><mi>a</mi><mi>b</mi></mfenced>"] = "{left [ {a} \",\" {b} right )}",
        ["<mtext>if \"x\"</mtext>"] = "\"if \\\"x\\\"\"",
        ["<mphantom><mi>x</mi></mphantom>"] = "phantom {x}",
        ["<mi mathvariant=\"bold\">v</mi><mi mathvariant=\"normal\">d</mi>"] = "bold nitalic v nitalic d",
        ["<mstyle><mi>x</mi></mstyle>"] = "{x}",
    };

    public static TheoryData<string> Sources => [.. Formulas.Keys];

    [Theory]
    [MemberData(nameof(Sources))]
    public void AnElementIsRead(string source)
    {
        string text = MathMlFormula.Read(Parse(source)).ShouldNotBeNull();
        text.ShouldBe(Formulas[source]);
        FormulaRenderer.Draw(text).ShouldNotBeNull().Text.ShouldNotContain("¿");
    }

    [Fact]
    public void TheAnnotationIsTakenAsItIs()
        => MathMlFormula.Read(Parse(
            "<semantics><mi>x</mi><annotation encoding=\"StarMath 5.0\">x cdot y</annotation></semantics>"))
            .ShouldBe("x cdot y");

    [Fact]
    public void ANestTooDeepIsDeclined()
    {
        XNamespace math = "http://www.w3.org/1998/Math/MathML";
        XElement inner = new(math + "mi", "x");
        for (int depth = 0; depth < 5000; depth++) inner = new XElement(math + "msqrt", inner);

        MathMlFormula.Read(new XElement(math + "math", inner)).ShouldBeNull();
    }

    [Fact]
    public void DamagedFormulasAreReadOrDeclined()
    {
        Random random = new(20261222);
        List<string> sources = [.. Formulas.Keys];
        for (int round = 0; round < 3000; round++)
        {
            XElement math = Parse(sources[random.Next(sources.Count)] + sources[random.Next(sources.Count)]);
            for (int change = 0; change < 3; change++)
            {
                List<XElement> all = [.. math.Descendants()];
                if (all.Count == 0) break;
                XElement one = all[random.Next(all.Count)];
                switch (random.Next(4))
                {
                    case 0: one.Remove(); break;
                    case 1: one.RemoveNodes(); break;
                    case 2: one.Name = all[random.Next(all.Count)].Name; break;
                    default: all[random.Next(all.Count)].Add(new XElement(one)); break;
                }
            }

            if (MathMlFormula.Read(math) is { } text) FormulaRenderer.Draw(text);
        }
    }

    /// <summary>The settings beside the formula give its size and its margins, which are twips.</summary>
    [Fact]
    public void TheSettingsAreTheFormat()
    {
        FormulaPicture plain = Draw(new Dictionary<string, string>());
        FormulaPicture large = Draw(new Dictionary<string, string> { ["BaseFontHeight"] = "24" });
        FormulaPicture inset = Draw(new Dictionary<string, string> { ["LeftMargin"] = "100", ["BottomMargin"] = "40" });

        large.Image.ViewBox.Height.Points.ShouldBe(plain.Image.ViewBox.Height.Points * 2, 0.1);
        inset.Image.ViewBox.Width.Points.ShouldBe(plain.Image.ViewBox.Width.Points + 5, 0.01);
        inset.Image.ViewBox.Height.Points.ShouldBe(plain.Image.ViewBox.Height.Points + 2, 0.01);
        inset.Ascent.ShouldBe(plain.Ascent);
    }

    private static FormulaPicture Draw(Dictionary<string, string> settings)
    {
        using MemoryStream package = OdfFormulaPackage.Write(
            "text", $"<office:body><office:text>{OdfFormulaPackage.Frame("")}</office:text></office:body>",
            "<mi>x</mi>", settings);
        using OdfFile file = OdfFile.Open(package);
        using Stream content = file.OpenPart("content.xml")!;
        XElement frame = XElement.Load(content).Descendants().Single(static e => e.Name.LocalName == "frame");

        return OdfFormula.Draw(frame, file).ShouldNotBeNull();
    }

    private static XElement Parse(string content)
        => XElement.Parse($"<math xmlns=\"http://www.w3.org/1998/Math/MathML\">{content}</math>", LoadOptions.PreserveWhitespace);
}
