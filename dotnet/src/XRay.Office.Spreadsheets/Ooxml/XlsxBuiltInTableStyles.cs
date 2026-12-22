namespace XRay.Office.Spreadsheets.Ooxml;

/// <summary>
/// The sixty table styles a workbook may name without defining: <c>TableStyleLight1</c> to
/// <c>Light21</c>, <c>TableStyleMedium1</c> to <c>Medium28</c> and <c>TableStyleDark1</c> to
/// <c>Dark11</c>.
/// </summary>
/// <remarks>
/// <para>
/// The data is ECMA-376's <c>presetTableStyles.xml</c>, taken from LibreOffice's own digest of it
/// (<c>sc/source/core/data/defaulttablestyles.inc</c>) and folded to one line a style by a script
/// rather than typed. A line is the style's name and its elements, separated by bars.
/// </para>
/// <para>
/// An element starts with the part it formats: <c>W</c> whole table, <c>H</c> header row,
/// <c>T</c> total row, <c>F</c>/<c>L</c> first and last column, <c>R</c>/<c>r</c> first and second
/// row stripe, <c>C</c>/<c>c</c> first and second column stripe. Then come its properties:
/// <c>f</c> fill, <c>t</c> text, <c>B</c> bold text, and the lines <c>u d l r h v</c> (top, bottom,
/// left, right, inner horizontal, inner vertical) with a weight: <c>-</c> thin, <c>=</c> medium,
/// <c>#</c> thick, <c>:</c> double. Each ends in a colour: a theme index, and a letter of
/// <see cref="Tints"/> when it is tinted.
/// </para>
/// </remarks>
internal static class XlsxBuiltInTableStyles
{
    /// <summary>The tints the presets use, by letter from <c>a</c>.</summary>
    public static ReadOnlySpan<double> Tints =>
    [
        -0.499984740745262, -0.3499862666707358, -0.249977111117893, -0.1499984740745262,
        0.1499984740745262, 0.249977111117893, 0.3999755851924192, 0.4499954222235786,
        0.5999938962981048, 0.7999816888943144,
    ];

    /// <summary>One preset's line, or null for a name that is none.</summary>
    public static string? Find(string name)
    {
        foreach (string line in Data.Split('\n'))
        {
            int bar = line.IndexOf(" | ", StringComparison.Ordinal);
            if (bar > 0 && line.AsSpan(0, bar).SequenceEqual(name)) return line[(bar + 3)..].TrimEnd('\r');
        }

        return null;
    }

    private const string Data = """
        TableStyleLight1 | W t1 u-1 d-1 | H B1 d-1 | T B1 u-1 | F B1 | L B1 | R f0d | C f0d
        TableStyleLight2 | W t4c u-4 d-4 | H B4c d-4 | T B4c u-4 | F B4c | L B4c | R f4j | C f4j
        TableStyleLight3 | W t5c u-5 d-5 | H B5c d-5 | T B5c u-5 | F B5c | L B5c | R f5j | C f5j
        TableStyleLight4 | W t6c u-6 d-6 | H B6c d-6 | T B6c u-6 | F B6c | L B6c | R f6j | C f6j
        TableStyleLight5 | W t7c u-7 d-7 | H B7c d-7 | T B7c u-7 | F B7c | L B7c | R f7j | C f7j
        TableStyleLight6 | W t8c u-8 d-8 | H B8c d-8 | T B8c u-8 | F B8c | L B8c | R f8j | C f8j
        TableStyleLight7 | W t9c u-9 d-9 | H B9c d-9 | T B9c u-9 | F B9c | L B9c | R f9j | C f9j
        TableStyleLight8 | W t1 u-1 d-1 l-1 r-1 | H f1 B0 | T B1 u:1 | F B1 | L B1 | R u-1 | r u-1 | C l-1 | c l-1
        TableStyleLight9 | W t1 u-4 d-4 l-4 r-4 | H f4 B0 | T B1 u:4 | F B1 | L B1 | R u-4 | r u-4 | C l-4 | c l-4
        TableStyleLight10 | W t1 u-5 d-5 l-5 r-5 | H f5 B0 | T B1 u:5 | F B1 | L B1 | R u-5 | r u-5 | C l-5 | c l-5
        TableStyleLight11 | W t1 u-6 d-6 l-6 r-6 | H f6 B0 | T B1 u:6 | F B1 | L B1 | R u-6 | r u-6 | C l-6 | c l-6
        TableStyleLight12 | W t1 u-7 d-7 l-7 r-7 | H f7 B0 | T B1 u:7 | F B1 | L B1 | R u-7 | r u-7 | C l-7 | c l-7
        TableStyleLight13 | W t1 u-8 d-8 l-8 r-8 | H f8 B0 | T B1 u:8 | F B1 | L B1 | R u-8 | r u-8 | C l-8 | c l-8
        TableStyleLight14 | W t1 u-9 d-9 l-9 r-9 | H f9 B0 | T B1 u:9 | F B1 | L B1 | R u-9 | r u-9 | C l-9 | c l-9
        TableStyleLight15 | W t1 u-1 d-1 l-1 r-1 h-1 v-1 | H B1 d=1 | T B1 u:1 | F B1 | L B1 | R f0d | C f0d
        TableStyleLight16 | W t1 u-4 d-4 l-4 r-4 h-4 v-4 | H B1 d=4 | T B1 u:4 | F B1 | L B1 | R f4j | C f4j
        TableStyleLight17 | W t1 u-5 d-5 l-5 r-5 h-5 v-5 | H B1 d=5 | T B1 u:5 | F B1 | L B1 | R f5j | C f5j
        TableStyleLight18 | W t1 u-6 d-6 l-6 r-6 h-6 v-6 | H B1 d=6 | T B1 u:6 | F B1 | L B1 | R f6j | C f6j
        TableStyleLight19 | W t1 u-7 d-7 l-7 r-7 h-7 v-7 | H B1 d=7 | T B1 u:7 | F B1 | L B1 | R f7j | C f7j
        TableStyleLight20 | W t1 u-8 d-8 l-8 r-8 h-8 v-8 | H B1 d=8 | T B1 u:8 | F B1 | L B1 | R f8j | C f8j
        TableStyleLight21 | W t1 u-9 d-9 l-9 r-9 h-9 v-9 | H B1 d=9 | T B1 u:9 | F B1 | L B1 | R f9j | C f9j
        TableStyleMedium1 | W t1 u-1 d-1 l-1 r-1 h-1 | H f1 B0 | T B1 u:1 | F B1 | L B1 | R f0d | C f0d
        TableStyleMedium2 | W t1 u-4g d-4g l-4g r-4g h-4g | H f4 B0 | T B1 u:4 | F B1 | L B1 | R f4j | C f4j
        TableStyleMedium3 | W t1 u-5g d-5g l-5g r-5g h-5g | H f5 B0 | T B1 u:5 | F B1 | L B1 | R f5j | C f5j
        TableStyleMedium4 | W t1 u-6g d-6g l-6g r-6g h-6g | H f6 B0 | T B1 u:6 | F B1 | L B1 | R f6j | C f6j
        TableStyleMedium5 | W t1 u-7g d-7g l-7g r-7g h-7g | H f7 B0 | T B1 u:7 | F B1 | L B1 | R f7j | C f7j
        TableStyleMedium6 | W t1 u-8g d-8g l-8g r-8g h-8g | H f8 B0 | T B1 u:8 | F B1 | L B1 | R f8j | C f8j
        TableStyleMedium7 | W t1 u-9g d-9g l-9g r-9g h-9g | H f9 B0 | T B1 u:9 | F B1 | L B1 | R f9j | C f9j
        TableStyleMedium8 | W f0d t1 h-0 v-0 | H f1 B0 d#0 | T f1 B0 u#0 | F f1 B0 | L f1 B0 | R f0b | C f0b
        TableStyleMedium9 | W f4j t1 h-0 v-0 | H f4 B0 d#0 | T f4 B0 u#0 | F f4 B0 | L f4 B0 | R f4i | C f4i
        TableStyleMedium10 | W f5j t1 h-0 v-0 | H f5 B0 d#0 | T f5 B0 u#0 | F f5 B0 | L f5 B0 | R f5i | C f5i
        TableStyleMedium11 | W f6j t1 h-0 v-0 | H f6 B0 d#0 | T f6 B0 u#0 | F f6 B0 | L f6 B0 | R f6i | C f6i
        TableStyleMedium12 | W f7j t1 h-0 v-0 | H f7 B0 d#0 | T f7 B0 u#0 | F f7 B0 | L f7 B0 | R f7i | C f7i
        TableStyleMedium13 | W f8j t1 h-0 v-0 | H f8 B0 d#0 | T f8 B0 u#0 | F f8 B0 | L f8 B0 | R f8i | C f8i
        TableStyleMedium14 | W f9j t1 h-0 v-0 | H f9 B0 d#0 | T f9 B0 u#0 | F f9 B0 | L f9 B0 | R f9i | C f9i
        TableStyleMedium15 | W t1 u=1 d=1 l-1 r-1 h-1 v-1 | H f1 B0 d=1 | T u:1 | F f1 B0 | L f1 B0 | R f0d | C f0d
        TableStyleMedium16 | W t1 u=1 d=1 | H f4 B0 d=1 | T u:1 | F f4 B0 | L f4 B0 | R f0d | C f0d
        TableStyleMedium17 | W t1 u=1 d=1 | H f5 B0 d=1 | T u:1 | F f5 B0 | L f5 B0 | R f0d | C f0d
        TableStyleMedium18 | W t1 u=1 d=1 | H f6 B0 d=1 | T u:1 | F f6 B0 | L f6 B0 | R f0d | C f0d
        TableStyleMedium19 | W t1 u=1 d=1 | H f7 B0 d=1 | T u:1 | F f7 B0 | L f7 B0 | R f0d | C f0d
        TableStyleMedium20 | W t1 u=1 d=1 | H f8 B0 d=1 | T u:1 | F f8 B0 | L f8 B0 | R f0d | C f0d
        TableStyleMedium21 | W t1 u=1 d=1 | H f9 B0 d=1 | T u:1 | F f9 B0 | L f9 B0 | R f0d | C f0d
        TableStyleMedium22 | W f0d t1 u-1 d-1 l-1 r-1 h-1 v-1 | H B1 | T B1 u=1 | F B1 | L B1 | R f0b | C f0b
        TableStyleMedium23 | W f4j t1 u-4g d-4g l-4g r-4g h-4g v-4g | H B1 | T B1 u=4 | F B1 | L B1 | R f4i | C f4i
        TableStyleMedium24 | W f5j t1 u-5g d-5g l-5g r-5g h-5g v-5g | H B1 | T B1 u=5 | F B1 | L B1 | R f5i | C f5i
        TableStyleMedium25 | W f6j t1 u-6g d-6g l-6g r-6g h-6g v-6g | H B1 | T B1 u=6 | F B1 | L B1 | R f6i | C f6i
        TableStyleMedium26 | W f7j t1 u-7g d-7g l-7g r-7g h-7g v-7g | H B1 | T B1 u=7 | F B1 | L B1 | R f7i | C f7i
        TableStyleMedium27 | W f8j t1 u-8g d-8g l-8g r-8g h-8g v-8g | H B1 | T B1 u=8 | F B1 | L B1 | R f8i | C f8i
        TableStyleMedium28 | W f9j t1 u-9g d-9g l-9g r-9g h-9g v-9g | H B1 | T B1 u=9 | F B1 | L B1 | R f9i | C f9i
        TableStyleDark1 | W f1h t0 | H f1 B0 d=0 | T f1e B0 u=0 | F f1f B0 r=0 | L f1f B0 l=0 | R f1f | C f1f
        TableStyleDark2 | W f4 t0 | H f1 B0 d=0 | T f4a B0 u=0 | F f4c B0 r=0 | L f4c B0 l=0 | R f4c | C f4c
        TableStyleDark3 | W f5 t0 | H f1 B0 d=0 | T f5a B0 u=0 | F f5c B0 r=0 | L f5c B0 l=0 | R f5c | C f5c
        TableStyleDark4 | W f6 t0 | H f1 B0 d=0 | T f6a B0 u=0 | F f6c B0 r=0 | L f6c B0 l=0 | R f6c | C f6c
        TableStyleDark5 | W f7 t0 | H f1 B0 d=0 | T f7a B0 u=0 | F f7c B0 r=0 | L f7c B0 l=0 | R f7c | C f7c
        TableStyleDark6 | W f8 t0 | H f1 B0 d=0 | T f8a B0 u=0 | F f8c B0 r=0 | L f8c B0 l=0 | R f8c | C f8c
        TableStyleDark7 | W f9 t0 | H f1 B0 d=0 | T f9a B0 u=0 | F f9c B0 r=0 | L f9c B0 l=0 | R f9c | C f9c
        TableStyleDark8 | W f0d | H f1 t0 | T B1 u:1 | F B1 | L B1 | R f0b | C f0b
        TableStyleDark9 | W f4j | H f5 t0 | T B1 u:1 | F B1 | L B1 | R f4i | C f4i
        TableStyleDark10 | W f6j | H f7 t0 | T B1 u:1 | F B1 | L B1 | R f6i | C f6i
        TableStyleDark11 | W f8j | H f9 t0 | T B1 u:1 | F B1 | L B1 | R f8i | C f8i
        """;
}
