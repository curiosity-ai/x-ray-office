using System.Xml.Linq;
using XRay.Office.Ooxml.DrawingML;
using XRay.Office.WordProcessing.Ooxml;
using Shouldly;

namespace XRay.Office.WordProcessing.Tests;

/// <summary>
/// The theme's faces for East Asian and complex scripts are the ones it lists for the document's
/// languages.
/// </summary>
public sealed class WordThemeFontsTests
{
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private static readonly XElement Part = XElement.Parse(
        $"""
        <a:theme xmlns:a="{A}"><a:themeElements><a:fontScheme name="Office">
          <a:majorFont><a:latin typeface="Cambria"/><a:ea typeface=""/><a:cs typeface=""/>
            <a:font script="Arab" typeface="Times New Roman"/></a:majorFont>
          <a:minorFont><a:latin typeface="Calibri"/><a:ea typeface="MS Gothic"/><a:cs typeface=""/>
            <a:font script="Arab" typeface="Arial"/><a:font script="Hant" typeface="PMingLiU"/></a:minorFont>
        </a:fontScheme></a:themeElements></a:theme>
        """);

    /// <summary>Arabic text set as <c>minorBidi</c> is Arial, and so is Latin text naming it (words-08).</summary>
    [Fact]
    public void TheComplexFaceIsTheOneListedForTheLanguagesScript()
    {
        DrawingFontScheme fonts = Fonts("""<w:themeFontLang w:val="en-US" w:bidi="ar-SA"/>""");

        fonts.MinorComplex.ShouldBe("Arial");
        fonts.MajorComplex.ShouldBe("Times New Roman");
        fonts.MinorAsian.ShouldBe("MS Gothic", "nothing chose another");
    }

    /// <summary>A region may choose between two scripts, and a script the theme lists nothing for is <c>a:ea</c>'s.</summary>
    [Theory]
    [InlineData("zh-TW", "PMingLiU")]
    [InlineData("zh-CN", "MS Gothic")]
    [InlineData("ja-JP", "MS Gothic")]
    public void TheAsianFaceFollowsTheRegion(string language, string face)
        => Fonts($"""<w:themeFontLang w:eastAsia="{language}"/>""").MinorAsian.ShouldBe(face);

    [Fact]
    public void WithoutALanguageTheThemeIsLeftAlone()
    {
        DrawingTheme theme = DrawingTheme.Read(Part).ShouldNotBeNull();
        WordThemeFonts.Choose(theme, Part, null).ShouldBeSameAs(theme);
        WordThemeFonts.Choose(null, null, null).ShouldBeNull();
    }

    private static DrawingFontScheme Fonts(string languages)
        => WordThemeFonts.Choose(
            DrawingTheme.Read(Part),
            Part,
            XElement.Parse($"""<w:settings xmlns:w="{W}">{languages}</w:settings>"""))
            .ShouldNotBeNull().Fonts.ShouldNotBeNull();
}
