using XRay.Office.Core.Geometry;

namespace XRay.Office.WordProcessing.Layout;

/// <summary>
/// The DrawingML preset a numbered shape type (<c>MSO_SPT</c>) draws as, for the two Word formats that
/// name shapes by number: an Escher shape in a <c>.doc</c> and a <c>v:shape</c> in a <c>.docx</c>.
/// </summary>
/// <remarks>
/// <para>
/// The numbers are <c>include/svx/msdffdef.hxx</c>:274 and the names <c>GETVMLShapeType</c>'s
/// (<c>filter/source/msfilter/util.cxx</c>:1072-1290). The types drawn some other way are absent: a
/// line, a picture frame, WordArt, and a freeform, whose path is its own.
/// </para>
/// <para>
/// The two vocabularies state an adjustment differently — in 21600ths of the shape there, in
/// hundred-thousandths of whatever each preset measures here — so a value is passed on only for a type
/// whose conversion is written out in <see cref="Adjustments"/>. Every other type is drawn at the
/// preset's own defaults: the right shape, slightly out of proportion. The line callouts are absent
/// for that reason, since their adjustments are the whole of where they point.
/// </para>
/// </remarks>
internal static class EscherPresets
{
    /// <summary>The handles a shape type can have: <c>DFF_Prop_adjustValue</c> to <c>adjust10Value</c>.</summary>
    public const int MostAdjustments = 10;

    /// <summary>The view box an adjustment is stated in.</summary>
    private const double ViewBox = 21600;

    /// <summary>What DrawingML calls the whole of a shape's side.</summary>
    private const double Whole = 100000;

    /// <summary>
    /// Whether the numbered type is the named preset upside down. The trapezoid is the only one:
    /// <c>mso_sptTrapezoidVert</c> is wide at the top and <c>trapezoid</c> at the bottom.
    /// </summary>
    public static bool IsPresetInverted(int shapeType) => shapeType == 8;

    /// <summary>The adjustments in the preset's own terms, or null to draw it at its defaults.</summary>
    /// <param name="shapeType">The <c>MSO_SPT</c>.</param>
    /// <param name="stated">What the shape states, by handle; null where it states nothing.</param>
    /// <param name="size">The shape's extent.</param>
    public static IReadOnlyDictionary<string, double>? Adjustments(
        int shapeType, IReadOnlyList<int?> stated, DocSize size)
    {
        double width = size.Width.Emu;
        double height = size.Height.Emu;
        double shortest = Math.Min(width, height);
        if (shortest <= 0) return null;

        double At(int index, int fallback)
            => (index < stated.Count ? stated[index] : null) ?? fallback;
        double Across(double value) => value / ViewBox * Whole * (width / shortest);
        double Down(double value) => value / ViewBox * Whole * (height / shortest);

        switch (shapeType)
        {
            // One handle, and the same quantity in both.
            case 2 or 5 or 10 or 11 or 16 or 21 or 22 or 84 or 85 or 86 or 184 or 185:
                return stated.Count > 0 && stated[0] is { } value
                    ? Named(value / ViewBox * Whole)
                    : null;

            // One handle measured across the width there and along the shorter side here.
            case 7 or 8 or 9:
                return stated.Count > 0 && stated[0] is { } inset ? Named(Across(inset)) : null;

            // The pentagon and the chevron: where the point starts there, a quarter of the width from its end
            // when nothing is stated, and how long it is here.
            case 15 or 55:
                return Named(Across(ViewBox - At(0, 16200)));

            // The callouts: the tip of the tail, from the corner there and from the middle here.
            case 61 or 62 or 63:
                return Named(
                    (At(0, 1400) / ViewBox * Whole) - (Whole / 2),
                    (At(1, 25920) / ViewBox * Whole) - (Whole / 2));

            // The block arrows: where the head starts and where the shaft's edge runs there, how
            // thick the shaft and how long the head here. mso_sptArrowDefault and its siblings.
            case 13:
                return Named(Shaft(At(1, 5400)), Across(ViewBox - At(0, 16200)));
            case 66:
                return Named(Shaft(At(1, 5400)), Across(At(0, 5400)));
            case 67:
                return Named(Shaft(At(1, 5400)), Down(ViewBox - At(0, 16200)));
            case 68:
                return Named(Shaft(At(1, 5400)), Down(At(0, 5400)));
            case 69:
                return Named(Shaft(At(1, 5400)), Across(At(0, 4300)));
            case 70:
                return Named(Shaft(At(0, 5400)), Down(At(1, 4300)));

            // The arrow callouts: the box's edge, half the head's edge, the head's base and the
            // shaft's edge there; the shaft, half the head, the head's length and the box here.
            case 77:
                return Named(
                    Down(ViewBox - (2 * At(3, 8100))), Down((ViewBox / 2) - At(1, 5400)),
                    Across(At(2, 3600)), (ViewBox - At(0, 7200)) / ViewBox * Whole);
            case 78:
                return Named(
                    Down(ViewBox - (2 * At(3, 8100))), Down((ViewBox / 2) - At(1, 5400)),
                    Across(ViewBox - At(2, 18000)), At(0, 14400) / ViewBox * Whole);
            case 79:
                return Named(
                    Across(ViewBox - (2 * At(3, 8100))), Across((ViewBox / 2) - At(1, 5400)),
                    Down(At(2, 3600)), (ViewBox - At(0, 7200)) / ViewBox * Whole);
            case 80:
                return Named(
                    Across(ViewBox - (2 * At(3, 8100))), Across((ViewBox / 2) - At(1, 5400)),
                    Down(ViewBox - At(2, 18000)), At(0, 14400) / ViewBox * Whole);

            default:
                return null;
        }

        static double Shaft(double edge) => (ViewBox - (2 * edge)) / ViewBox * Whole;
    }

    // Every preset names its handles adj1, adj2 and so on, except the ones with a single handle.
    private static Dictionary<string, double> Named(params ReadOnlySpan<double> values)
    {
        Dictionary<string, double> named = [];
        if (values.Length == 1) named["adj"] = values[0];
        else for (int i = 0; i < values.Length; i++) named[$"adj{i + 1}"] = values[i];
        return named;
    }

    /// <summary>The preset's name, or null for a type drawn as its rectangle or in some other way.</summary>
    /// <param name="shapeType">The <c>MSO_SPT</c>.</param>
    public static string? NameOf(int shapeType) => shapeType switch
    {
        1 or 202 => "rect",
        2 => "roundRect",
        3 => "ellipse",
        4 => "diamond",
        5 => "triangle",
        6 => "rtTriangle",
        7 => "parallelogram",
        8 => "trapezoid",
        9 => "hexagon",
        10 => "octagon",
        11 => "plus",
        12 => "star5",
        13 => "rightArrow",
        15 => "homePlate",
        16 => "cube",
        17 => "wedgeRoundRectCallout",
        18 => "star16",
        19 => "arc",
        21 => "plaque",
        22 => "can",
        23 => "donut",
        33 => "bentConnector2",
        34 => "bentConnector3",
        35 => "bentConnector4",
        36 => "bentConnector5",
        37 => "curvedConnector2",
        38 => "curvedConnector3",
        39 => "curvedConnector4",
        40 => "curvedConnector5",
        53 => "ribbon",
        54 => "ribbon2",
        55 => "chevron",
        56 => "pentagon",
        57 => "noSmoking",
        58 => "star8",
        59 => "star16",
        60 => "star32",
        61 => "wedgeRectCallout",
        62 => "wedgeRoundRectCallout",
        63 => "wedgeEllipseCallout",
        64 => "wave",
        65 => "foldedCorner",
        66 => "leftArrow",
        67 => "downArrow",
        68 => "upArrow",
        69 => "leftRightArrow",
        70 => "upDownArrow",
        71 => "irregularSeal1",
        72 => "irregularSeal2",
        73 => "lightningBolt",
        74 => "heart",
        76 => "quadArrow",
        77 => "leftArrowCallout",
        78 => "rightArrowCallout",
        79 => "upArrowCallout",
        80 => "downArrowCallout",
        81 => "leftRightArrowCallout",
        82 => "upDownArrowCallout",
        83 => "quadArrowCallout",
        84 => "bevel",
        85 => "leftBracket",
        86 => "rightBracket",
        87 => "leftBrace",
        88 => "rightBrace",
        89 => "leftUpArrow",
        90 => "bentUpArrow",
        91 => "bentArrow",
        92 => "star24",
        93 => "stripedRightArrow",
        94 => "notchedRightArrow",
        95 => "blockArc",
        96 => "smileyFace",
        97 => "verticalScroll",
        98 => "horizontalScroll",
        99 => "circularArrow",
        101 => "uturnArrow",
        102 => "curvedRightArrow",
        103 => "curvedLeftArrow",
        104 => "curvedUpArrow",
        105 => "curvedDownArrow",
        106 => "cloudCallout",
        107 => "ellipseRibbon",
        108 => "ellipseRibbon2",
        109 => "flowChartProcess",
        110 => "flowChartDecision",
        111 => "flowChartInputOutput",
        112 => "flowChartPredefinedProcess",
        113 => "flowChartInternalStorage",
        114 => "flowChartDocument",
        115 => "flowChartMultidocument",
        116 => "flowChartTerminator",
        117 => "flowChartPreparation",
        118 => "flowChartManualInput",
        119 => "flowChartManualOperation",
        120 => "flowChartConnector",
        121 => "flowChartPunchedCard",
        122 => "flowChartPunchedTape",
        123 => "flowChartSummingJunction",
        124 => "flowChartOr",
        125 => "flowChartCollate",
        126 => "flowChartSort",
        127 => "flowChartExtract",
        128 => "flowChartMerge",
        129 => "flowChartOfflineStorage",
        130 => "flowChartOnlineStorage",
        131 => "flowChartMagneticTape",
        132 => "flowChartMagneticDisk",
        133 => "flowChartMagneticDrum",
        134 => "flowChartDisplay",
        135 => "flowChartDelay",
        176 => "flowChartAlternateProcess",
        177 => "flowChartOffpageConnector",
        182 => "leftRightUpArrow",
        183 => "sun",
        184 => "moon",
        185 => "bracketPair",
        186 => "bracePair",
        187 => "star4",
        188 => "doubleWave",
        189 => "actionButtonBlank",
        190 => "actionButtonHome",
        191 => "actionButtonHelp",
        192 => "actionButtonInformation",
        193 => "actionButtonForwardNext",
        194 => "actionButtonBackPrevious",
        195 => "actionButtonEnd",
        196 => "actionButtonBeginning",
        197 => "actionButtonReturn",
        198 => "actionButtonDocument",
        199 => "actionButtonSound",
        200 => "actionButtonMovie",
        _ => null,
    };
}
