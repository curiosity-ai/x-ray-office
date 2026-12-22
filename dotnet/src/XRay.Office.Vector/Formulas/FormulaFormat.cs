namespace XRay.Office.Vector.Formulas;

/// <summary>The font a kind of formula text is set in: <c>FNT_*</c> (<c>starmath/inc/format.hxx</c>).</summary>
public enum FormulaFontRole
{
    /// <summary>Identifiers, italic by default.</summary>
    Variable,

    /// <summary>Function names.</summary>
    Function,

    /// <summary>Numbers.</summary>
    Number,

    /// <summary>Quoted text.</summary>
    Text,

    /// <summary>The <c>serif</c> attribute.</summary>
    Serif,

    /// <summary>The <c>sans</c> attribute.</summary>
    Sans,

    /// <summary>The <c>fixed</c> attribute.</summary>
    Fixed,

    /// <summary>Operators, brackets and signs.</summary>
    Math,
}

/// <summary>A distance, as a percentage of the font height: <c>DIS_*</c>.</summary>
public enum FormulaDistance
{
    /// <summary>Between the parts of an expression.</summary>
    Horizontal,

    /// <summary>Between lines.</summary>
    Vertical,

    /// <summary>Above a radicand.</summary>
    Root,

    /// <summary>How far a superscript rises.</summary>
    Superscript,

    /// <summary>How far a subscript drops.</summary>
    Subscript,

    /// <summary>Between a numerator and the bar.</summary>
    Numerator,

    /// <summary>Between the bar and a denominator.</summary>
    Denominator,

    /// <summary>How far a fraction bar runs past its terms.</summary>
    Fraction,

    /// <summary>A fraction bar's thickness.</summary>
    StrokeWidth,

    /// <summary>Above an operator, under its upper limit.</summary>
    UpperLimit,

    /// <summary>Under an operator, above its lower limit.</summary>
    LowerLimit,

    /// <summary>How much taller than its body a scaled bracket is.</summary>
    BracketSize,

    /// <summary>Between a bracket and its body.</summary>
    BracketSpace,

    /// <summary>Between matrix rows.</summary>
    MatrixRow,

    /// <summary>Between matrix columns.</summary>
    MatrixColumn,

    /// <summary>Between an ornament and its body.</summary>
    OrnamentSize,

    /// <summary>Between two ornaments.</summary>
    OrnamentSpace,

    /// <summary>How much an operator is enlarged.</summary>
    OperatorSize,

    /// <summary>Between an operator and its body.</summary>
    OperatorSpace,

    /// <summary>To the left of the formula, in twips.</summary>
    LeftSpace,

    /// <summary>To the right of the formula, in twips.</summary>
    RightSpace,

    /// <summary>Above the formula, in twips.</summary>
    TopSpace,

    /// <summary>Under the formula, in twips.</summary>
    BottomSpace,

    /// <summary>How much taller than its body an unscaled bracket is, when those scale too.</summary>
    NormalBracketSize,
}

/// <summary>A size relative to the base size, in percent: <c>SIZ_*</c>.</summary>
public enum FormulaRelativeSize
{
    /// <summary>Text.</summary>
    Text,

    /// <summary>Sub- and superscripts.</summary>
    Index,

    /// <summary>Function names.</summary>
    Function,

    /// <summary>Operators.</summary>
    Operator,

    /// <summary>Limits.</summary>
    Limits,
}

/// <summary>One role's font.</summary>
/// <param name="Family">The family asked for.</param>
/// <param name="IsBold">Whether it is bold.</param>
/// <param name="IsItalic">Whether it is italic.</param>
public readonly record struct FormulaFontChoice(string Family, bool IsBold = false, bool IsItalic = false);

/// <summary>
/// How a formula is set: <c>SmFormat</c> with its defaults (<c>starmath/source/format.cxx</c>).
/// </summary>
/// <remarks>
/// A Word equation always takes <see cref="Default"/>: LibreOffice's OOXML import reads neither the run's
/// size nor its colour nor <c>m:mathPr</c>. An ODF formula states its own in its settings stream.
/// </remarks>
public sealed class FormulaFormat
{
    private readonly int[] _distances =
    [
        10, 5, 0, 20, 20, 0, 0, 10, 5, 0, 0, 5, 5, 3, 30, 0, 0, 50, 20, 0, 0, 0, 0, 0,
    ];

    private readonly int[] _sizes = [100, 60, 100, 100, 60];

    private readonly FormulaFontChoice[] _fonts =
    [
        new("Times New Roman", IsItalic: true),
        new("Times New Roman"),
        new("Times New Roman"),
        new("Times New Roman"),
        new("Times New Roman"),
        new("Helvetica"),
        new("Courier"),
        new(MathFamily),
    ];

    private readonly int _baseHeight = 240;

    /// <summary>The family of the operators, <c>FONTNAME_MATH</c>.</summary>
    public const string MathFamily = "OpenSymbol";

    /// <summary>The largest base size accepted, 128 pt: <c>SetFontSize</c>'s ceiling.</summary>
    public const int MaximumBaseHeight = 128 * 20;

    /// <summary>LibreOffice's defaults: 12 pt, centred.</summary>
    public static FormulaFormat Default { get; } = new();

    /// <summary>The base font height, in twips.</summary>
    public int BaseHeight
    {
        get => _baseHeight;
        init => _baseHeight = Math.Clamp(value, 40, MaximumBaseHeight);
    }

    /// <summary>Whether the formula is set compactly, for a line of text.</summary>
    public bool IsTextMode { get; init; }

    /// <summary>Whether brackets grow without <c>left</c> and <c>right</c>.</summary>
    public bool ScalesNormalBrackets { get; init; }

    /// <summary>Which Greek symbols are italic: 0 none, 1 all, 2 the lower case.</summary>
    public int GreekStyle { get; init; }

    /// <summary>How lines and terms are aligned: -1 left, 0 centred, 1 right.</summary>
    public int Alignment { get; init; }

    /// <summary>A distance, in percent of the font height.</summary>
    public int Distance(FormulaDistance distance) => _distances[(int)distance];

    /// <summary>A relative size, in percent.</summary>
    public int Size(FormulaRelativeSize size) => _sizes[(int)size];

    /// <summary>A role's font.</summary>
    public FormulaFontChoice Font(FormulaFontRole role) => _fonts[(int)role];

    /// <summary>The same format with some of its numbers and fonts replaced.</summary>
    /// <param name="distances">Distances to replace; each is kept between 0 and 1000.</param>
    /// <param name="sizes">Relative sizes to replace; each is kept between 5 and 1000.</param>
    /// <param name="fonts">Fonts to replace.</param>
    public FormulaFormat With(
        IReadOnlyDictionary<FormulaDistance, int>? distances,
        IReadOnlyDictionary<FormulaRelativeSize, int>? sizes,
        IReadOnlyDictionary<FormulaFontRole, FormulaFontChoice>? fonts)
    {
        FormulaFormat copy = new()
        {
            BaseHeight = BaseHeight,
            IsTextMode = IsTextMode,
            ScalesNormalBrackets = ScalesNormalBrackets,
            GreekStyle = GreekStyle,
            Alignment = Alignment,
        };
        _distances.CopyTo(copy._distances, 0);
        _sizes.CopyTo(copy._sizes, 0);
        _fonts.CopyTo(copy._fonts, 0);

        foreach ((FormulaDistance key, int value) in distances ?? new Dictionary<FormulaDistance, int>())
            copy._distances[(int)key] = Math.Clamp(value, 0, 1000);
        foreach ((FormulaRelativeSize key, int value) in sizes ?? new Dictionary<FormulaRelativeSize, int>())
            copy._sizes[(int)key] = Math.Clamp(value, 5, 1000);
        foreach ((FormulaFontRole key, FormulaFontChoice value) in fonts ?? new Dictionary<FormulaFontRole, FormulaFontChoice>())
            copy._fonts[(int)key] = value;

        return copy;
    }
}
