using XRay.Office.WordProcessing.Layout;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// A <c>w:lvlOverride</c> with a level of its own changes what it states and nothing else.
/// </summary>
/// <remarks>
/// <c>ListDef::GetMergedPropertyValues</c> lays the override over the abstract level. Taken as the whole
/// level, an override without a <c>w:start</c> began at zero, and a template numbered 4.4.6 in Word and
/// LibreOffice was numbered 4.4.0 here (words-02).
/// </remarks>
public sealed class LevelOverrideMergeTests
{
    private const string Abstract = """
        <w:abstractNum w:abstractNumId="1"><w:multiLevelType w:val="multilevel"/>
          <w:lvl w:ilvl="0"><w:start w:val="6"/><w:numFmt w:val="decimal"/><w:lvlText w:val="4.4.%1"/>
            <w:pPr><w:ind w:left="1440" w:hanging="720"/></w:pPr></w:lvl>
        </w:abstractNum>
        """;

    private const string Item = """
        <w:p><w:pPr><w:numPr><w:ilvl w:val="0"/><w:numId w:val="1"/></w:numPr></w:pPr><w:r><w:t>Item</w:t></w:r></w:p>
        """;

    [Fact]
    public void WhatTheOverrideLeavesUnsaidComesFromTheAbstractLevel()
    {
        PageParagraph item = Items("""<w:lvl w:ilvl="0"><w:pPr><w:ind w:left="2160"/></w:pPr></w:lvl>""")[0];

        item.Label.ShouldNotBeNull().Text.ShouldBe("4.4.6");

        // One attribute at a time: the override's indent and the abstract level's hanging one.
        item.DeclaredFormat.StartIndent.Points.ShouldBe(108, 0.05);
        item.DeclaredFormat.FirstLineIndent.Points.ShouldBe(-36, 0.05);
    }

    [Fact]
    public void WhatItStatesWins()
        => Items("""<w:lvl w:ilvl="0"><w:start w:val="2"/><w:lvlText w:val="(%1)"/></w:lvl>""")
            .Select(item => item.Label.ShouldNotBeNull().Text).ShouldBe(["(2)", "(3)"]);

    private static List<PageParagraph> Items(string replacement)
        => [.. MiniDocx.Layout(
            Item + Item,
            numbering: $"""
                {Abstract}<w:num w:numId="1"><w:abstractNumId w:val="1"/>
                <w:lvlOverride w:ilvl="0">{replacement}</w:lvlOverride></w:num>
                """).Paragraphs];
}
