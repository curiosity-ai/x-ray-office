using System.Text;
using System.Xml.Linq;

using XRay.Office.Core.Threading;
using XRay.Office.Vector.Formulas;

namespace XRay.Office.Ooxml.OfficeMath;

/// <summary>
/// Reads an <c>m:oMath</c> into the formula language of LibreOffice Math, which
/// <see cref="FormulaRenderer"/> lays out.
/// </summary>
/// <remarks>
/// <para>
/// This follows <c>starmath/source/ooxmlimport.cxx</c> as LibreOffice 26.8.4.1 has it, defaults and gaps
/// included: a run's size and colour are not read, a skewed fraction gets a bar, a box draws no border, an
/// n-ary's <c>m:limLoc</c> is ignored, and the ampersands that align an equation array are drawn. Its output
/// was compared, string for string, with what that version stores for each construct.
/// </para>
/// <para>
/// It departs from it where that import loses part of the formula or leaves error marks in it. An n-ary operator
/// that Math has no word for (a union, a logical and) is drawn; so are a bracket it has no word for on one side
/// only, and a bar between two of them; a phantom that is shown is read; and so is text inside a tracked
/// insertion or a content control.
/// </para>
/// </remarks>
public static class OfficeMathFormula
{
    /// <summary>How deep a formula is followed; it is untrusted input and this recurses.</summary>
    private const int MaxDepth = 200;

    /// <summary>Reads a formula.</summary>
    /// <param name="formula">The <c>m:oMath</c>.</param>
    /// <returns>Null for one that is nested too deeply or is too long.</returns>
    public static string? Read(XElement formula)
    {
        ArgumentNullException.ThrowIfNull(formula);

        if (Argument(formula, 0) is not { } text) return null;

        // An empty argument is a placeholder, except the one a brace without a script has.
        text = text.Replace("{}", "<?>", StringComparison.Ordinal).Replace("{ }", "{}", StringComparison.Ordinal);
        return text.Length <= FormulaRenderer.MaximumLength ? text : null;
    }

    private static XElement? Child(XElement? element, string name)
    {
        if (element is null) return null;
        foreach (XElement child in element.Elements())
        {
            if (child.Name.LocalName == name) return child;
        }

        return null;
    }

    /// <summary>A property's value; null when the property or its value is absent.</summary>
    private static string? Value(XElement? properties, string name)
        => Child(properties, name)?.Attributes().FirstOrDefault(a => a.Name.LocalName == "val")?.Value;

    private static string Character(XElement? properties, string name, string absent)
        => Value(properties, name) is { Length: > 0 } value ? value[..1] : absent;

    private static bool Flag(XElement? properties, string name, bool withoutValue = false)
        => Child(properties, name) is not null
           && (Value(properties, name) is { } value ? value is "1" or "true" or "on" or "t" : withoutValue);

    /// <summary>The parts of an argument, joined by spaces.</summary>
    private static string? Argument(XElement? argument, int depth)
    {
        if (argument is null) return string.Empty;
        if (depth > MaxDepth) return null;

        OfficeOperation.Poll();
        StringBuilder text = new();
        foreach (XElement part in argument.Elements())
        {
            if (Part(part, depth + 1) is not { } read) return null;
            if (read.Length == 0) continue;
            if (text.Length + read.Length > FormulaRenderer.MaximumLength) return null;
            if (text.Length > 0) text.Append(' ');
            text.Append(read);
        }

        return text.ToString();
    }

    private static string? Part(XElement part, int depth)
    {
        string? Read(string name) => Argument(Child(part, name), depth);
        XElement? properties = Child(part, part.Name.LocalName + "Pr");

        switch (part.Name.LocalName)
        {
            case "r":
                return Run(part, properties);

            case "acc":
                return Read("e") is { } accented
                    ? $"{Accent(Character(properties, "chr", "\u0302")[0])} {{{accented}}}"
                    : null;

            case "bar":
                return Read("e") is { } barred
                    ? (Value(properties, "pos") == "top" ? "overline {" : "underline {") + barred + "}"
                    : null;

            case "box":
                return Read("e");

            case "borderBox":
                return Read("e") is { } bordered
                    ? Flag(properties, "strikeH") ? $"overstrike {{{bordered}}}" : bordered
                    : null;

            case "phant":
                return Child(properties, "show") is null || Flag(properties, "show", withoutValue: true)
                    ? Read("e")
                    : string.Empty;

            case "ins" or "moveTo" or "sdt" or "sdtContent" or "smartTag" or "customXml" or "hyperlink":
                return Argument(part, depth);

            case "d":
                return Delimiters(part, properties, depth);

            case "eqArr":
                return Rows(part.Elements().Where(static e => e.Name.LocalName == "e"), "#", depth) is { } rows
                    ? $"stack {{{rows}}}"
                    : null;

            case "m":
                return Matrix(part, depth);

            case "f":
                if (Read("num") is not { } numerator || Read("den") is not { } denominator) return null;
                return Value(properties, "type") switch
                {
                    "lin" => $"{{{numerator}}} / {{{denominator}}}",
                    "noBar" => $"binom {{{numerator}}} {{{denominator}}}",
                    _ => $"{{{numerator}}} over {{{denominator}}}",
                };

            case "func":
                if (Read("fName") is not { } name || Read("e") is not { } applied) return null;
                if (name.StartsWith("lim csub {", StringComparison.Ordinal)) name = "lim from {" + name[10..];
                return $"{name} {{{applied}}}";

            case "limLow" or "limUpp":
                return Read("e") is { } limited && Read("lim") is { } limit
                    ? Limit(limited, limit, part.Name.LocalName == "limLow")
                    : null;

            case "groupChr":
                return Read("e") is { } grouped ? Group(grouped, properties) : null;

            case "nary":
                return Nary(part, properties, depth);

            case "rad":
                if (Read("deg") is not { } degree || Read("e") is not { } radicand) return null;
                return Flag(properties, "degHide") ? $"sqrt {{{radicand}}}" : $"nroot {{{degree}}} {{{radicand}}}";

            case "sPre":
                return Read("sub") is { } below && Read("sup") is { } above && Read("e") is { } prefixed
                    ? $"{{{prefixed}}} lsub {{{below}}} lsup {{{above}}}"
                    : null;

            case "sSub":
                return Read("e") is { } lowered && Read("sub") is { } sub ? $"{{{lowered}}} rsub {{{sub}}}" : null;

            case "sSubSup":
                return Read("e") is { } both && Read("sub") is { } lower && Read("sup") is { } upper
                    ? $"{{{both}}} rsub {{{lower}}} rsup {{{upper}}}"
                    : null;

            case "sSup":
                if (Read("e") is not { } raised || Read("sup") is not { } sup) return null;
                return sup == "'" ? $"{{{raised}}} {{{sup}}}" : $"{{{raised}}} ^ {{{sup}}}";

            default:
                return string.Empty;
        }
    }

    private static string Accent(char accent) => accent switch
    {
        '\u00AF' or '\u0304' => "bar",
        '\u02C7' or '\u030C' => "check",
        '\u00B4' or '\u0301' => "acute",
        '\u0305' => "overline",
        '\u0060' or '\u0300' => "grave",
        '\u02D8' or '\u0306' => "breve",
        '\u02DA' or '\u030A' => "circle",
        '\u2192' or '\u20D7' => "widevec",
        '\u20D6' => "wideleftvec",
        '\u20D1' => "wideharpoon",
        '\u20D0' => "wideleftharpoon",
        '\u02DC' or '\u0303' => "widetilde",
        '\u005E' or '\u0302' => "widehat",
        '\u02D9' or '\u0307' => "dot",
        '\u00A8' or '\u0308' => "ddot",
        '\u20DB' => "dddot",
        _ => "acute",
    };

    private static string? Delimiters(XElement part, XElement? properties, int depth)
    {
        string opening = Value(properties, "begChr") ?? "(";
        string closing = Value(properties, "endChr") ?? ")";
        string separator = Value(properties, "sepChr") ?? "|";

        opening = opening switch
        {
            "" => "left none ",
            "{" => "left lbrace ",
            "\u27E6" => "left ldbracket ",
            "|" => "left lline ",
            "\u2016" or "\u2225" => "left ldline ",
            "\u27E8" or "\u2329" => "left langle ",
            "(" or "[" or ")" or "]" => "left " + opening,
            _ => opening,
        };
        closing = closing switch
        {
            "" => " right none",
            "}" => " right rbrace",
            "\u27E7" => " right rdbracket",
            "|" => " right rline",
            "\u2016" or "\u2225" => " right rdline",
            "\u27E9" or "\u232A" => " right rangle",
            ")" or "]" or "(" or "[" => " right " + closing,
            _ => closing,
        };

        // Any other bracket is a character of its own and does not pair: Math wants a `right` for each `left`,
        // and an `mline` only between the two.
        bool opens = opening.StartsWith("left ", StringComparison.Ordinal);
        bool closes = closing.StartsWith(" right ", StringComparison.Ordinal);
        if (opens && !closes) closing = " right none " + closing;
        if (closes && !opens) opening += " left none ";
        if (separator == "|") separator = opens || closes ? " mline " : " \"|\" ";

        StringBuilder text = new(opening);
        bool isFirst = true;
        foreach (XElement argument in part.Elements())
        {
            if (argument.Name.LocalName != "e") continue;
            if (Argument(argument, depth) is not { } read) return null;
            if (!isFirst) text.Append(separator);
            isFirst = false;
            text.Append(read);
        }

        return text.Append(closing).ToString();
    }

    private static string? Rows(IEnumerable<XElement> rows, string separator, int depth)
    {
        StringBuilder text = new();
        foreach (XElement row in rows)
        {
            if (Argument(row, depth) is not { } read) return null;
            if (text.Length > 0) text.Append(separator);
            text.Append(' ').Append(read).Append(' ');
        }

        return text.Length > 0 ? text.ToString() : "  ";
    }

    private static string? Matrix(XElement matrix, int depth)
    {
        StringBuilder text = new("matrix {");
        bool isFirstRow = true;
        foreach (XElement row in matrix.Elements())
        {
            if (row.Name.LocalName != "mr") continue;
            if (!isFirstRow) text.Append(" ## ");
            isFirstRow = false;

            bool isFirst = true;
            foreach (XElement cell in row.Elements())
            {
                if (cell.Name.LocalName != "e") continue;
                if (Argument(cell, depth) is not { } read) return null;
                if (!isFirst) text.Append(" # ");
                isFirst = false;
                text.Append(read);
            }
        }

        return text.Append('}').ToString();
    }

    private static string Limit(string body, string limit, bool isLower)
    {
        string brace = isLower ? " underbrace { }" : " overbrace { }";
        if (body.EndsWith(brace, StringComparison.Ordinal)) return body[..^2] + limit + "}";
        return body + (isLower ? " csub {" : " csup {") + limit + "}";
    }

    private static string Group(string body, XElement? properties)
    {
        string sign = Character(properties, "chr", "\u23DF");
        bool isTop = Value(properties, "pos") == "top";
        return (isTop, sign) switch
        {
            (true, "\u23DE") => $"{{{body}}} overbrace {{ }}",
            (false, "\u23DF") => $"{{{body}}} underbrace {{ }}",
            (true, _) => $"{{{body}}} csup {{{sign}}}",
            _ => $"{{{body}}} csub {{{sign}}}",
        };
    }

    private static string? Nary(XElement part, XElement? properties, int depth)
    {
        if (Argument(Child(part, "sub"), depth) is not { } sub
            || Argument(Child(part, "sup"), depth) is not { } sup
            || Argument(Child(part, "e"), depth) is not { } body)
        {
            return null;
        }

        string sign = Character(properties, "chr", "\u222B");
        StringBuilder text = new(sign[0] switch
        {
            '\u222B' => "int",
            '\u222C' => "iint",
            '\u222D' => "iiint",
            '\u222E' => "lint",
            '\u222F' => "llint",
            '\u2230' => "lllint",
            '\u220F' => "prod",
            '\u2210' => "coprod",
            '\u2211' => "sum",
            _ => "oper " + (char.IsSymbol(sign[0]) || char.IsLetter(sign[0]) ? sign : "\u2211"),
        });
        if (!Flag(properties, "subHide")) text.Append(" from {").Append(sub).Append('}');
        if (!Flag(properties, "supHide")) text.Append(" to {").Append(sup).Append('}');
        return text.Append(" {").Append(body).Append('}').ToString();
    }

    private static string Run(XElement run, XElement? properties)
    {
        bool isLiteral = Flag(properties, "nor", withoutValue: true) || Flag(properties, "lit", withoutValue: true);
        string script = Value(properties, "scr") ?? string.Empty;

        StringBuilder text = new();
        foreach (XElement piece in run.Elements())
        {
            if (piece.Name.LocalName != "t") continue;

            string value = script == "double-struck" ? NumberSets(piece.Value) : piece.Value;
            bool preserves = piece.Attribute(XNamespace.Xml + "space")?.Value == "preserve";
            text.Append(preserves ? value : value.Trim(' ', '\t', '\n', '\r'));
        }

        return script.Length > 0 ? text.ToString() : Escape(text.ToString(), isLiteral);
    }

    /// <summary>Writes double-struck letters as the number sets Math has words for.</summary>
    private static string NumberSets(string text)
    {
        StringBuilder result = new();
        foreach (Rune rune in text.EnumerateRunes())
        {
            string letter = rune.ToString();
            result.Append(letter is "C" or "N" or "Q" or "R" or "Z" or "c" or "n" or "q" or "r" or "z"
                ? $" set{letter} "
                : Escape(letter, false));
        }

        return result.ToString();
    }

    /// <summary>
    /// Keeps the characters of a run from being read as formula language: <c>encloseOrEscapeLiteral</c>.
    /// </summary>
    private static string Escape(string text, bool isLiteral)
    {
        // An operator that is a run of its own is an operator, in the operator's font; in a longer run it is a
        // character of the text.
        if (text is "+" or "-" or "*" or "/" or "=" or "<" or ">") return text;
        if (isLiteral) return "\"" + text.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

        StringBuilder result = new(text.Length + 8);
        foreach (char c in text)
        {
            switch (c)
            {
                case '"':
                    result.Append("\"\\\"\"");
                    break;
                case ' ' or '\t' or '\n' or '\r' or '+' or '-' or '*' or '/' or '=' or '^' or '_' or '#' or '%'
                    or '>' or '<' or '&' or '|' or '~' or '`':
                    result.Append('"').Append(c).Append('"');
                    break;
                case '{' or '}' or '(' or ')' or '[' or ']':
                    result.Append('\\').Append(c);
                    break;
                default:
                    result.Append(c);
                    break;
            }
        }

        // A run that is a word of the language is text, unless it is one that takes what follows it.
        string escaped = result.ToString();
        return FormulaRenderer.IsReserved(escaped) ? "\"" + escaped + "\"" : escaped;
    }
}
