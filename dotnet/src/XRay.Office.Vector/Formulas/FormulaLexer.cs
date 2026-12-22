using System.Globalization;

namespace XRay.Office.Vector.Formulas;

/// <summary>
/// Splits formula text into tokens: <c>SmParser5::NextToken</c> (<c>starmath/source/parse5.cxx</c>) with the
/// character classes of <c>cclass_Unicode::parseText</c> (<c>i18npool</c>).
/// </summary>
internal sealed class FormulaLexer(string text)
{
    private int _at;

    /// <summary>The current token.</summary>
    public FormulaToken Current { get; set; }

    /// <summary>Whether something other than a space follows directly.</summary>
    public bool IsJoined => _at < text.Length && !IsSpace(text[_at]);

    public bool Is(FormulaTokenGroups groups) => (Current.Groups & groups) != 0;

    public bool Is(FormulaTokenType type) => Current.Type == type;

    /// <summary>Reads the next token.</summary>
    public void Next()
    {
        if (!SkipToToken())
        {
            Current = new FormulaToken(FormulaTokenType.End, string.Empty, string.Empty);
            return;
        }

        int start = _at;
        char first = text[start];

        if (char.IsAsciiDigit(first) || (first == '.' && start + 1 < text.Length && char.IsAsciiDigit(text[start + 1])))
        {
            _at = EndOfNumber(start);
            Current = new FormulaToken(FormulaTokenType.Number, string.Empty, text[start.._at], Level: 5);
            return;
        }

        if (first == '"')
        {
            ReadQuoted();
            return;
        }

        int letters = EndOfLetters(start);
        if (letters > start)
        {
            _at = letters;
            string word = text[start..letters];
            Current = FormulaTables.TryKeyword(word, out FormulaToken keyword)
                ? keyword
                : new FormulaToken(FormulaTokenType.Ident, string.Empty, word, Level: 5);
            return;
        }

        ReadSign(start);
    }

    /// <summary>Reads the number after <c>size</c> or <c>color rgb</c>: <c>NextTokenFontSize</c>.</summary>
    public void NextSize()
    {
        if (!SkipToToken())
        {
            Current = new FormulaToken(FormulaTokenType.End, string.Empty, string.Empty);
            return;
        }

        int start = _at;
        int end = start;
        while (end < text.Length && (char.IsAsciiHexDigitUpper(text[end]) || (end > start && text[end] is '.' or ','))) end++;
        while (end > start && text[end - 1] == ',') end--;
        if (end > start && text[start] != '.')
        {
            _at = end;
            Current = new FormulaToken(FormulaTokenType.Hex, string.Empty, text[start..end], Level: 5);
            return;
        }

        FormulaTokenType type = text[start] switch
        {
            '*' => FormulaTokenType.Multiply,
            '+' => FormulaTokenType.Plus,
            '-' => FormulaTokenType.Minus,
            '/' => FormulaTokenType.Divideby,
            _ => FormulaTokenType.None,
        };
        int letters = EndOfLetters(start);
        _at = letters > start ? letters : start + 1;
        Current = new FormulaToken(type, string.Empty, text[start.._at]);
    }

    /// <summary>Reads the name after <c>color</c>: <c>NextTokenColor</c>.</summary>
    public void NextColour()
    {
        if (!SkipToToken())
        {
            Current = new FormulaToken(FormulaTokenType.End, string.Empty, string.Empty);
            return;
        }

        int start = _at;
        int letters = EndOfLetters(start);
        if (letters > start)
        {
            _at = letters;
            Current = FormulaTables.TryColour(text[start..letters], out FormulaToken colour)
                ? colour
                : new FormulaToken(FormulaTokenType.Error, string.Empty, string.Empty);
            return;
        }

        _at = start + 1;
        Current = text[start] == '#' && !Matches(start, "##")
            ? new FormulaToken(FormulaTokenType.Hex, string.Empty, "hex", FormulaTokenGroups.Color)
            : new FormulaToken(FormulaTokenType.None, string.Empty, string.Empty);
    }

    private static bool IsSpace(char c) => CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator;

    private bool Matches(int at, string sign) => string.CompareOrdinal(text, at, sign, 0, sign.Length) == 0;

    /// <summary>Skips spaces, line ends and <c>%%</c> comments; false at the end.</summary>
    private bool SkipToToken()
    {
        while (_at < text.Length)
        {
            char c = text[_at];
            if (IsSpace(c) || c is '\t' or '\v' or '\n' or '\r')
            {
                _at++;
            }
            else if (Matches(_at, "%%"))
            {
                while (_at < text.Length && text[_at] != '\n') _at++;
            }
            else
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The end of a number: digits, one decimal point, and commas that a digit follows.</summary>
    private int EndOfNumber(int start)
    {
        bool hasPoint = false;
        int at = start;
        for (; at < text.Length; at++)
        {
            char c = text[at];
            if (char.IsAsciiDigit(c)) continue;
            if (c == '.' && !hasPoint)
            {
                hasPoint = true;
                continue;
            }

            if (c == ',' && !hasPoint && at + 1 < text.Length && char.IsAsciiDigit(text[at + 1])) continue;
            break;
        }

        return at;
    }

    /// <summary>
    /// The end of a word. Beside letters it holds the marks and middle dots that <c>cclass_Unicode</c>
    /// lets continue one, and the angle brackets and quotation marks it counts as letters.
    /// </summary>
    private int EndOfLetters(int start)
    {
        int at = start;
        while (at < text.Length && IsWordPart(at, at == start)) at += char.IsSurrogatePair(text, at) ? 2 : 1;
        return at;
    }

    private bool IsWordPart(int at, bool isFirst) => CharUnicodeInfo.GetUnicodeCategory(text, at) switch
    {
        UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
            or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter => true,
        UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark => !isFirst,
        UnicodeCategory.OtherPunctuation => !isFirst && text[at] is
            '\u00B7' or '\u0387' or '\u055F' or '\u05F4' or '\u2027' or '\u30FB'
                or '\uFE13' or '\uFE55' or '\uFF1A' or '\uFF65',
        _ => text[at] is (>= '\u3008' and <= '\u300F') or '\u2018' or '\u2019' or '\u201C' or '\u201D',
    };

    private void ReadQuoted()
    {
        System.Text.StringBuilder content = new();
        int at = _at + 1;
        while (at < text.Length && text[at] != '"')
        {
            if (text[at] == '\\' && at + 1 < text.Length && text[at + 1] == '"') at++;
            content.Append(text[at++]);
        }

        _at = Math.Min(at + 1, text.Length);
        Current = new FormulaToken(FormulaTokenType.Text, string.Empty, content.ToString(), Level: 5);
    }

    private void ReadSign(int start)
    {
        // The two-character signs first; the order inside a pair matters.
        foreach ((string sign, FormulaToken token) in Signs)
        {
            if (!Matches(start, sign)) continue;

            _at = start + sign.Length;
            Current = token;
            return;
        }

        if (text[start] == '%')
        {
            int end = EndOfLetters(start + 1);
            if (end > start + 1)
            {
                while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '.')) end++;
                _at = end;
                Current = new FormulaToken(FormulaTokenType.Special, string.Empty, text[start..end], Level: 5);
                return;
            }

            _at = start + 1;
            Current = new FormulaToken(FormulaTokenType.Text, string.Empty, "%", Level: 5);
            return;
        }

        if (text[start] == '.' && start < text.Length - 1)
        {
            int end = start;
            do end++;
            while ((text[end] == '.' || char.IsAsciiDigit(text[end])) && end < text.Length - 1);
            _at = end;
            Current = new FormulaToken(FormulaTokenType.Number, string.Empty, text[start..end], Level: 5);
            return;
        }

        int length = char.IsSurrogate(text[start]) ? Math.Min(2, text.Length - start) : 1;
        _at = start + length;
        Current = new FormulaToken(FormulaTokenType.Character, string.Empty, text.Substring(start, length), Level: 5);
    }

    private static readonly (string Sign, FormulaToken Token)[] Signs =
    [
        Sign("<?>", FormulaTokenType.Place, "\u2751", 0, 5),
        Sign("<<", FormulaTokenType.Ll, "\u226A", FormulaTokenGroups.Relation, 0),
        Sign("<=", FormulaTokenType.Le, "\u2264", FormulaTokenGroups.Relation, 0),
        Sign("<-", FormulaTokenType.Leftarrow, "\u2190", FormulaTokenGroups.Standalone, 5),
        Sign("<>", FormulaTokenType.Neq, "\u2260", FormulaTokenGroups.Relation, 0),
        Sign("<", FormulaTokenType.Lt, "<", FormulaTokenGroups.Relation, 0),
        Sign(">=", FormulaTokenType.Ge, "\u2265", FormulaTokenGroups.Relation, 0),
        Sign(">>", FormulaTokenType.Gg, "\u226B", FormulaTokenGroups.Relation, 0),
        Sign(">", FormulaTokenType.Gt, ">", FormulaTokenGroups.Relation, 0),
        Sign("_", FormulaTokenType.Rsub, "", FormulaTokenGroups.Power, 0),
        Sign("^", FormulaTokenType.Rsup, "", FormulaTokenGroups.Power, 0),
        Sign("[", FormulaTokenType.Lbracket, "[", FormulaTokenGroups.LBrace, 5),
        Sign("]", FormulaTokenType.Rbracket, "]", FormulaTokenGroups.RBrace, 0),
        Sign("(", FormulaTokenType.Lparent, "(", FormulaTokenGroups.LBrace, 5),
        Sign(")", FormulaTokenType.Rparent, ")", FormulaTokenGroups.RBrace, 0),
        Sign("{", FormulaTokenType.Lgroup, "{", 0, 5),
        Sign("}", FormulaTokenType.Rgroup, "}", 0, 0),
        Sign("\\", FormulaTokenType.Escape, "", 0, 5),
        Sign("`", FormulaTokenType.Sblank, "", FormulaTokenGroups.Blank, 5),
        Sign("~", FormulaTokenType.Blank, "", FormulaTokenGroups.Blank, 5),
        Sign("|", FormulaTokenType.Or, "\u2228", FormulaTokenGroups.Sum, 0),
        Sign("##", FormulaTokenType.Dpound, "", 0, 0),
        Sign("#", FormulaTokenType.Pound, "", 0, 0),
        Sign("&", FormulaTokenType.And, "\u2227", FormulaTokenGroups.Product, 0),
        Sign("*", FormulaTokenType.Multiply, "\u2217", FormulaTokenGroups.Product, 0),
        Sign("+-", FormulaTokenType.Plusminus, "\u00B1", FormulaTokenGroups.UnOper | FormulaTokenGroups.Sum, 5),
        Sign("+", FormulaTokenType.Plus, "+", FormulaTokenGroups.UnOper | FormulaTokenGroups.Sum, 5),
        Sign("-+", FormulaTokenType.Minusplus, "\u2213", FormulaTokenGroups.UnOper | FormulaTokenGroups.Sum, 5),
        Sign("->", FormulaTokenType.Rightarrow, "\u2192", FormulaTokenGroups.Standalone, 5),
        Sign("-", FormulaTokenType.Minus, "\u2212", FormulaTokenGroups.UnOper | FormulaTokenGroups.Sum, 5),
        Sign("/", FormulaTokenType.Divideby, "/", FormulaTokenGroups.Product, 0),
        Sign("=", FormulaTokenType.Assign, "=", FormulaTokenGroups.Relation, 0),
    ];

    private static (string, FormulaToken) Sign(
        string sign, FormulaTokenType type, string symbol, FormulaTokenGroups groups, int level)
        => (sign, new FormulaToken(type, symbol, sign, groups, level));
}
