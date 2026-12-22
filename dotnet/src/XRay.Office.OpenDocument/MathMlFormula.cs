using System.Text;
using System.Xml.Linq;

using XRay.Office.Core.Threading;
using XRay.Office.Vector.Formulas;

namespace XRay.Office.OpenDocument;

/// <summary>
/// Reads presentation MathML into the formula language of LibreOffice Math, which <see cref="FormulaRenderer"/>
/// lays out.
/// </summary>
/// <remarks>
/// A formula LibreOffice wrote carries its own text beside the MathML, as an annotation, and that is taken as it
/// is. The elements are read for the files of other programs. An operator that lacks an operand where Math's
/// grammar wants one is written as text, so that no error mark is drawn.
/// </remarks>
public static class MathMlFormula
{
    /// <summary>How deep a formula is followed; it is untrusted input and this recurses.</summary>
    private const int MaxDepth = 200;

    private const string Annotation = "StarMath 5.0";

    /// <summary>Reads a formula.</summary>
    /// <param name="math">The <c>math</c> element.</param>
    /// <returns>Null for one that is nested too deeply or is too long.</returns>
    public static string? Read(XElement math)
    {
        ArgumentNullException.ThrowIfNull(math);

        XElement? annotation = math.Elements().Where(static child => child.Name.LocalName == "semantics").Elements()
            .FirstOrDefault(static child => child.Name.LocalName == "annotation"
                && child.Attribute("encoding")?.Value == Annotation);
        string? text = annotation is null ? Row(math.Elements(), 0) : annotation.Value;
        return text?.Length <= FormulaRenderer.MaximumLength ? text : null;
    }

    private static string? Attribute(XElement element, string name)
        => element.Attributes().FirstOrDefault(a => a.Name.LocalName == name)?.Value;

    /// <summary>A sequence, with its fences paired and its operators given operands.</summary>
    private static string? Row(IEnumerable<XElement> elements, int depth)
    {
        if (depth > MaxDepth) return null;

        List<XElement> parts = [.. elements.Where(static e => e.Name.LocalName is not ("annotation" or "annotation-xml"))];
        string[] fences = Fences(parts);
        StringBuilder text = new();
        bool afterOperand = false;

        for (int i = 0; i < parts.Count; i++)
        {
            OfficeOperation.Poll();
            string? read;
            if (fences[i] is { Length: > 0 } fence)
            {
                read = fence;
                afterOperand = !fence.StartsWith("left ", StringComparison.Ordinal);
            }
            else if (Sign(parts[i]) is { } sign && Word(sign) is { } word)
            {
                bool beforeOperand = i + 1 < parts.Count && IsOperand(parts[i + 1], fences[i + 1]);
                bool stands = beforeOperand && (afterOperand || sign is "+" or "-" or "\u2212" or "\u00B1" or "\u2213");
                read = stands ? word : Quote(sign);
                afterOperand = !stands;
            }
            else
            {
                read = Part(parts[i], depth + 1);
                afterOperand = true;
            }

            if (read is null || text.Length + read.Length > FormulaRenderer.MaximumLength) return null;
            if (read.Length == 0) continue;
            if (text.Length > 0) text.Append(' ');
            text.Append(read);
        }

        return text.ToString();
    }

    private static bool IsOperand(XElement element, string fence)
        => fence.Length > 0
            ? fence.StartsWith("left ", StringComparison.Ordinal)
            : Sign(element) is not { } sign || Word(sign) is null;

    private static string? Sign(XElement element)
        => element.Name.LocalName == "mo" ? element.Value.Trim() : null;

    /// <summary>The brackets of a row that pair, as <c>left</c> and <c>right</c>; empty for everything else.</summary>
    private static string[] Fences(List<XElement> parts)
    {
        string[] fences = new string[parts.Count];
        Array.Fill(fences, string.Empty);
        Stack<(int Index, string Sign)> open = new();

        for (int i = 0; i < parts.Count; i++)
        {
            if (Sign(parts[i]) is not { } sign) continue;

            if (Closing(sign) is not null && sign is not ("|" or "\u2016"))
            {
                open.Push((i, sign));
            }
            else if (open.TryPeek(out (int Index, string Sign) opening) && Closing(opening.Sign) == sign)
            {
                open.Pop();
                Pair(opening.Index, i, opening.Sign, sign);
            }
        }

        // A bar says neither which way it faces nor what it belongs to, so only a pair around everything counts.
        if (parts.Count > 2 && Sign(parts[0]) is "|" or "\u2016" && Sign(parts[^1]) == Sign(parts[0]))
        {
            string bar = Sign(parts[0])!;
            Pair(0, parts.Count - 1, bar, bar);
        }

        return fences;

        void Pair(int first, int last, string opening, string closing)
        {
            fences[first] = "left " + Bracket(opening, true);
            fences[last] = "right " + Bracket(closing, false);
        }
    }

    private static string? Closing(string opening) => opening switch
    {
        "(" => ")",
        "[" => "]",
        "{" => "}",
        "|" => "|",
        "\u2016" => "\u2016",
        "\u27E8" => "\u27E9",
        "\u2329" => "\u232A",
        "\u230A" => "\u230B",
        "\u2308" => "\u2309",
        "\u27E6" => "\u27E7",
        _ => null,
    };

    private static string Bracket(string sign, bool opens) => sign switch
    {
        "(" or ")" or "[" or "]" => sign,
        "{" => "lbrace",
        "}" => "rbrace",
        "|" => opens ? "lline" : "rline",
        "\u2016" => opens ? "ldline" : "rdline",
        "\u27E8" or "\u2329" => "langle",
        "\u27E9" or "\u232A" => "rangle",
        "\u230A" => "lfloor",
        "\u230B" => "rfloor",
        "\u2308" => "lceil",
        "\u2309" => "rceil",
        "\u27E6" => "ldbracket",
        "\u27E7" => "rdbracket",
        _ => "none",
    };

    /// <summary>The word for an operator that stands between two operands, or null for any other sign.</summary>
    private static string? Word(string sign) => sign switch
    {
        "+" or "=" or "<" or ">" or "/" => sign,
        "-" or "\u2212" => "-",
        "\u00B1" => "+-",
        "\u2213" => "-+",
        "\u00D7" => "times",
        "\u22C5" or "\u00B7" => "cdot",
        "\u00F7" => "div",
        "*" or "\u2217" => "*",
        "\u2218" => "circ",
        "\u2264" => "<=",
        "\u2265" => ">=",
        "\u2A7D" => "leslant",
        "\u2A7E" => "geslant",
        "\u2260" => "<>",
        "\u2248" => "approx",
        "\u2261" => "equiv",
        "\u223C" => "sim",
        "\u2243" => "simeq",
        "\u221D" => "prop",
        "\u226A" => "<<",
        "\u226B" => ">>",
        "\u2208" => "in",
        "\u2209" => "notin",
        "\u220B" => "owns",
        "\u2282" => "subset",
        "\u2286" => "subseteq",
        "\u2283" => "supset",
        "\u2287" => "supseteq",
        "\u222A" => "union",
        "\u2229" => "intersection",
        "\u2227" => "and",
        "\u2228" => "or",
        "\u2225" => "parallel",
        "\u22A5" => "ortho",
        "\u2192" => "toward",
        "\u21D0" => "dlarrow",
        "\u21D2" => "drarrow",
        "\u21D4" => "dlrarrow",
        "\u2295" => "oplus",
        "\u2297" => "otimes",
        _ => null,
    };

    private static string? Large(XElement element) => Sign(element) switch
    {
        "\u2211" => "sum",
        "\u220F" => "prod",
        "\u2210" => "coprod",
        "\u222B" => "int",
        "\u222C" => "iint",
        "\u222D" => "iiint",
        "\u222E" => "lint",
        "\u222F" => "llint",
        "\u2230" => "lllint",
        "\u22C3" => "oper \u22C3",
        "\u22C2" => "oper \u22C2",
        "\u22C0" => "oper \u22C0",
        "\u22C1" => "oper \u22C1",
        _ => null,
    };

    private static string Quote(string text)
        => text.Length == 0 ? string.Empty : "\"" + text.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private static string? Part(XElement part, int depth)
    {
        if (depth > MaxDepth) return null;

        List<XElement> children = [.. part.Elements()];
        string? Child(int index) => index < children.Count ? Row([children[index]], depth) : string.Empty;

        switch (part.Name.LocalName)
        {
            case "mi":
                return Styled(part, Letters(part.Value.Trim()));

            case "mn":
                string number = part.Value.Trim();
                return Styled(part, number.All(char.IsAsciiDigit) ? number : Quote(number));

            case "mo":
                return Large(part) is { } large ? $"{{{large} {{}}}}" : Sign(part) switch
                {
                    "(" or ")" or "[" or "]" or "{" or "}" => "\\" + Sign(part),
                    "\u2061" or "\u2062" or "\u2063" or "\u2064" => string.Empty,
                    var sign => Quote(sign!),
                };

            case "mtext" or "ms":
                return Quote(part.Value);

            case "mspace" or "maligngroup" or "malignmark" or "annotation" or "annotation-xml" or "none":
                return string.Empty;

            case "semantics" or "maction":
                return Child(0) is { } first ? $"{{{first}}}" : null;

            case "mphantom":
                return Row(children, depth) is { } hidden ? $"phantom {{{hidden}}}" : null;

            case "menclose":
                if (Row(children, depth) is not { } enclosed) return null;
                return Attribute(part, "notation") switch
                {
                    "radical" => $"sqrt {{{enclosed}}}",
                    "horizontalstrike" => $"overstrike {{{enclosed}}}",
                    _ => $"{{{enclosed}}}",
                };

            case "mfrac":
                if (Child(0) is not { } numerator || Child(1) is not { } denominator) return null;
                if (Attribute(part, "bevelled") == "true") return $"{{{{{numerator}}} wideslash {{{denominator}}}}}";
                return Attribute(part, "linethickness")?.TrimStart('0', '.') is { } thickness
                    && !thickness.Any(char.IsAsciiDigit) && Attribute(part, "linethickness")!.Contains('0', StringComparison.Ordinal)
                        ? $"{{binom {{{numerator}}} {{{denominator}}}}}"
                        : $"{{{{{numerator}}} over {{{denominator}}}}}";

            case "msqrt":
                return Row(children, depth) is { } radicand ? $"sqrt {{{radicand}}}" : null;

            case "mroot":
                return Child(0) is { } rooted && Child(1) is { } degree ? $"nroot {{{degree}}} {{{rooted}}}" : null;

            case "msub" or "msup" or "msubsup" or "munder" or "mover" or "munderover":
                return Scripts(part.Name.LocalName, children, depth);

            case "mmultiscripts":
                return Prescripts(children, depth);

            case "mtable":
                return Table(children, depth);

            case "mfenced":
                return Fenced(part, children, depth);

            default:
                return Row(children, depth) is { } inner ? $"{{{inner}}}" : null;
        }
    }

    /// <summary>One letter is a variable; more are a name, which is upright.</summary>
    private static string Letters(string text)
        => new System.Globalization.StringInfo(text).LengthInTextElements == 1 && char.IsLetter(text[0])
            ? text
            : Quote(text);

    private static string Styled(XElement part, string text)
    {
        if (text.Length == 0) return text;
        return Attribute(part, "mathvariant") switch
        {
            "normal" when text[0] != '"' => $"nitalic {text}",
            "bold" => $"bold nitalic {text}",
            "italic" when text[0] == '"' => $"ital {text}",
            "bold-italic" => $"bold ital {text}",
            "double-struck" when text is "C" or "N" or "Q" or "R" or "Z" => $"set{text}",
            "sans-serif" => $"font sans {text}",
            "monospace" => $"font fixed {text}",
            _ => text,
        };
    }

    private static string? Scripts(string kind, List<XElement> children, int depth)
    {
        if (children.Count == 0) return string.Empty;

        XElement body = children[0];
        bool isLimits = kind[1] is 'u' or 'o';
        int above = kind is "msubsup" or "munderover" ? 2 : kind is "msup" or "mover" ? 1 : 0;
        XElement? below = kind is "msup" or "mover" ? null : children.ElementAtOrDefault(1);
        XElement? over = above == 0 ? null : children.ElementAtOrDefault(above);

        string? lower = below is null ? string.Empty : Row([below], depth);
        string? upper = over is null ? string.Empty : Row([over], depth);
        if (lower is null || upper is null) return null;

        if (Large(body) is { } large)
        {
            StringBuilder limits = new("{" + large);
            if (below is not null) limits.Append(isLimits ? " from {" : " _ {").Append(lower).Append('}');
            if (over is not null) limits.Append(isLimits ? " to {" : " ^ {").Append(upper).Append('}');
            return limits.Append(" {}}").ToString();
        }

        if (Row([body], depth) is not { } based) return null;

        if (kind == "mover" && over is not null && Accent(Sign(over)) is { } accent) return $"{{{accent} {{{based}}}}}";
        if (kind == "munder" && below is not null && Sign(below) is "_" or "\u00AF" or "\u0332")
            return $"{{underline {{{based}}}}}";
        if (kind == "mover" && over is not null && Sign(over) == "\u23DE") return $"{{{{{based}}} overbrace {{}}}}";
        if (kind == "munder" && below is not null && Sign(below) == "\u23DF") return $"{{{{{based}}} underbrace {{}}}}";

        StringBuilder text = new($"{{{{{based}}}");
        if (below is not null) text.Append(isLimits ? " csub {" : " rsub {").Append(lower).Append('}');
        if (over is not null) text.Append(isLimits ? " csup {" : " rsup {").Append(upper).Append('}');
        return text.Append('}').ToString();
    }

    private static string? Accent(string? sign) => sign switch
    {
        "^" or "\u02C6" or "\u0302" => "widehat",
        "~" or "\u02DC" or "\u0303" => "widetilde",
        "\u00AF" or "\u203E" or "\u0305" or "_" => "overline",
        "\u02D9" or "." or "\u0307" => "dot",
        "\u00A8" or "\u0308" => "ddot",
        "\u20DB" => "dddot",
        "\u2192" or "\u20D7" => "widevec",
        "\u2190" or "\u20D6" => "wideleftvec",
        "\u21C0" or "\u20D1" => "wideharpoon",
        "\u21BC" or "\u20D0" => "wideleftharpoon",
        "\u02C7" or "\u030C" => "check",
        "\u00B4" or "\u0301" => "acute",
        "`" or "\u0300" => "grave",
        "\u02D8" or "\u0306" => "breve",
        "\u02DA" or "\u030A" => "circle",
        _ => null,
    };

    private static string? Prescripts(List<XElement> children, int depth)
    {
        if (children.Count == 0) return string.Empty;
        if (Row([children[0]], depth) is not { } based) return null;

        int before = children.FindIndex(static child => child.Name.LocalName == "mprescripts");
        int after = before < 0 ? children.Count : before;

        StringBuilder text = new($"{{{{{based}}}");
        if (!Append("rsub", 1, after) || !Append("rsup", 2, after)) return null;
        if (before >= 0 && (!Append("lsub", before + 1, children.Count) || !Append("lsup", before + 2, children.Count)))
            return null;
        return text.Append('}').ToString();

        // The scripts alternate, lower and upper; the ones of a side share one place.
        bool Append(string word, int from, int to)
        {
            StringBuilder scripts = new();
            for (int i = from; i < to; i += 2)
            {
                if (Row([children[i]], depth) is not { } read) return false;
                scripts.Append(read).Append(' ');
            }

            if (!string.IsNullOrWhiteSpace(scripts.ToString())) text.Append(' ').Append(word).Append(" {").Append(scripts).Append('}');
            return true;
        }
    }

    private static string? Table(List<XElement> rows, int depth)
    {
        List<List<XElement>> cells =
            [.. rows.Where(static row => row.Name.LocalName is "mtr" or "mlabeledtr").Select(static row => row.Elements()
                .Skip(row.Name.LocalName == "mlabeledtr" ? 1 : 0).Where(static cell => cell.Name.LocalName == "mtd").ToList())];
        int columns = cells.Count == 0 ? 0 : cells.Max(static row => row.Count);
        if (columns == 0) return string.Empty;
        if ((long)columns * cells.Count > FormulaRenderer.MaximumLength / 4) return null;

        StringBuilder text = new("{matrix {");
        for (int row = 0; row < cells.Count; row++)
        {
            if (row > 0) text.Append(" ## ");
            for (int column = 0; column < columns; column++)
            {
                if (column > 0) text.Append(" # ");
                string? read = column < cells[row].Count ? Row(cells[row][column].Elements(), depth) : string.Empty;
                if (read is null || text.Length + read.Length > FormulaRenderer.MaximumLength) return null;
                text.Append('{').Append(read).Append('}');
            }
        }

        return text.Append("}}").ToString();
    }

    private static string? Fenced(XElement part, List<XElement> children, int depth)
    {
        string opening = Attribute(part, "open")?.Trim() ?? "(";
        string closing = Attribute(part, "close")?.Trim() ?? ")";
        string separators = string.Concat((Attribute(part, "separators") ?? ",").Where(static c => !char.IsWhiteSpace(c)));

        StringBuilder text = new($"{{left {Bracket(opening, true)}");
        for (int i = 0; i < children.Count; i++)
        {
            if (i > 0 && separators.Length > 0)
                text.Append(' ').Append(Quote(separators[Math.Min(i - 1, separators.Length - 1)].ToString()));
            if (Row([children[i]], depth) is not { } read) return null;
            if (text.Length + read.Length > FormulaRenderer.MaximumLength) return null;
            text.Append(" {").Append(read).Append('}');
        }

        return text.Append(" right ").Append(Bracket(closing, false)).Append('}').ToString();
    }
}
