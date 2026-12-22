using System.Xml.Linq;
using XRay.Office.Ooxml.DrawingML;

namespace XRay.Office.WordProcessing.Ooxml;

/// <summary>
/// The theme's East Asian and complex-script faces, once the document's languages have chosen them.
/// </summary>
/// <remarks>
/// <para>
/// Word's own themes leave <c>a:ea</c> and <c>a:cs</c> empty and list a face per script instead —
/// <c>&lt;a:font script="Arab" typeface="Arial"/&gt;</c> — and <c>w:themeFontLang</c> in the settings says
/// which script the document's <c>minorEastAsia</c> and <c>minorBidi</c> mean. LibreOffice looks there
/// first and at <c>a:ea</c>/<c>a:cs</c> only when the list has nothing
/// (<c>ThemeHandler::getFontNameForTheme</c>, <c>sw/source/writerfilter/dmapper/ThemeHandler.cxx</c>).
/// </para>
/// <para>
/// It matters to Latin text too: a run may name its <c>w:asciiTheme</c> as <c>minorBidi</c>, which is how
/// Word writes "Arial" where the complex-script face of the theme is Arial.
/// </para>
/// </remarks>
internal static class WordThemeFonts
{
    /// <summary>The theme with its script faces chosen, or the theme itself when nothing chooses any.</summary>
    /// <param name="theme">The theme as read.</param>
    /// <param name="part">The <c>a:theme</c> root it was read from.</param>
    /// <param name="settings">The <c>w:settings</c> root.</param>
    public static DrawingTheme? Choose(DrawingTheme? theme, XElement? part, XElement? settings)
    {
        if (theme?.Fonts is not { } fonts) return theme;
        if (Word.Child(settings, "themeFontLang") is not { } languages) return theme;

        string? asian = ScriptOf(Word.Attribute(languages, "eastAsia"));
        string? complex = ScriptOf(Word.Attribute(languages, "bidi"));
        if (asian is null && complex is null) return theme;

        XElement? scheme = Drawing.Child(Drawing.Child(part, "themeElements") ?? part, "fontScheme");
        XElement? major = Drawing.Child(scheme, "majorFont");
        XElement? minor = Drawing.Child(scheme, "minorFont");

        return theme with
        {
            Fonts = fonts with
            {
                MajorAsian = FaceFor(major, asian) ?? fonts.MajorAsian,
                MajorComplex = FaceFor(major, complex) ?? fonts.MajorComplex,
                MinorAsian = FaceFor(minor, asian) ?? fonts.MinorAsian,
                MinorComplex = FaceFor(minor, complex) ?? fonts.MinorComplex,
            },
        };
    }

    private static string? FaceFor(XElement? fontSet, string? script)
    {
        if (fontSet is null || script is null) return null;

        foreach (XElement font in fontSet.Elements())
        {
            if (font.Name.LocalName == "font" && Drawing.Attribute(font, "script") == script)
                return Drawing.Attribute(font, "typeface") is { Length: > 0 } name ? name : null;
        }

        return null;
    }

    /// <summary>
    /// The script tag a theme lists a language's face under, or null for one written in Latin letters
    /// or not known: <c>fromLCIDToScriptTag</c> in the same C++ file.
    /// </summary>
    private static string? ScriptOf(string? language)
    {
        if (string.IsNullOrEmpty(language)) return null;
        if (language.Contains("-Latn", StringComparison.OrdinalIgnoreCase)) return null;

        string[] parts = language.Split('-', '_');
        bool IsIn(string region) => string.Equals(parts[^1], region, StringComparison.OrdinalIgnoreCase);

        switch (parts[0].ToLowerInvariant())
        {
            case "ar" or "fa" or "ur" or "ps" or "prs" or "ks": return "Arab";
            case "sd": return IsIn("IN") ? "Deva" : "Arab";
            case "pa": return IsIn("PK") ? "Arab" : "Guru";
            case "hy": return "Armn";
            case "bn" or "as" or "mni": return "Beng";
            case "iu": return "Cans";
            case "chr": return "Cher";
            case "ru" or "bg" or "uk" or "be" or "tg" or "kk" or "ky" or "tt" or "mn" or "ba" or "sah" or "mk":
                return "Cyrl";
            case "hi" or "mr" or "sa" or "kok" or "ne": return "Deva";
            case "am" or "ti": return "Ethi";
            case "ka": return "Geor";
            case "el": return "Grek";
            case "gu": return "Gujr";
            case "ko": return "Hang";
            case "zh": return IsIn("TW") || IsIn("HK") || IsIn("MO") || IsIn("Hant") ? "Hant" : "Hans";
            case "he" or "iw" or "yi": return "Hebr";
            case "ja": return "Jpan";
            case "km": return "Khmr";
            case "kn": return "Knda";
            case "lo": return "Laoo";
            case "ml": return "Mlym";
            case "my": return "Mymr";
            case "or": return "Orya";
            case "si": return "Sinh";
            case "syr": return "Syrc";
            case "ta": return "Taml";
            case "te": return "Telu";
            case "dv": return "Thaa";
            case "th": return "Thai";
            case "bo" or "dz": return "Tibt";
            case "ug": return "Uigh";
            case "vi": return "Viet";
            case "ii": return "Yiii";
            default: return null;
        }
    }
}
