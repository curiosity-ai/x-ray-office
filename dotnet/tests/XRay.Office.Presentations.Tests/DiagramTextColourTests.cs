using System.Xml.Linq;
using XRay.Office.Ooxml.DrawingML;
using Shouldly;

namespace XRay.Office.Presentations.Tests;

/// <summary>What colour a diagram this lays out itself writes its text in.</summary>
public class DiagramTextColourTests
{
    private const string Namespaces =
        "xmlns:dgm=\"http://schemas.openxmlformats.org/drawingml/2006/diagram\" "
        + "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"";

    private static string? Colour(string textColours, string fontReference)
    {
        XElement theme = XElement.Parse(
            $"<a:theme {Namespaces}><a:themeElements><a:clrScheme name=\"t\">"
            + "<a:dk1><a:srgbClr val=\"000000\"/></a:dk1><a:lt1><a:srgbClr val=\"FEFEFE\"/></a:lt1>"
            + "<a:accent1><a:srgbClr val=\"4F81BD\"/></a:accent1></a:clrScheme></a:themeElements></a:theme>");

        DiagramStyles styles = DiagramStyles.Read(
            XElement.Parse(
                $"<dgm:styleDef {Namespaces}><dgm:styleLbl name=\"node1\"><dgm:style><a:lnRef idx=\"2\"/><a:fillRef idx=\"1\"/>"
                + $"<a:effectRef idx=\"0\"/><a:fontRef idx=\"minor\">{fontReference}</a:fontRef></dgm:style></dgm:styleLbl></dgm:styleDef>"),
            XElement.Parse(
                $"<dgm:colorsDef {Namespaces}><dgm:styleLbl name=\"node1\"><dgm:txFillClrLst>{textColours}</dgm:txFillClrLst>"
                + "</dgm:styleLbl></dgm:colorsDef>"),
            theme,
            DrawingTheme.Read(theme));

        return styles.FontReference("node1", 0).ShouldNotBeNull()
            .Descendants().FirstOrDefault(element => element.Name.LocalName == "srgbClr")?.Attribute("val")?.Value;
    }

    /// <summary>
    /// The colour part PowerPoint writes has no text colour for a solid node, whose white is the
    /// quick style's: without it the text falls to black on the node's dark fill.
    /// </summary>
    [Fact]
    public void AnEmptyListLeavesTheQuickStylesColour()
        => Colour("", "<a:schemeClr val=\"lt1\"/>").ShouldBe("FEFEFE");

    [Fact]
    public void AStatedListComesFirst()
        => Colour("<a:schemeClr val=\"accent1\"/>", "<a:schemeClr val=\"lt1\"/>").ShouldBe("4F81BD");

    [Fact]
    public void NeitherIsNoColour()
        => Colour("", "").ShouldBeNull();
}
