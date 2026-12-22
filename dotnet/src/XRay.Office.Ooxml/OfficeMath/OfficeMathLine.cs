using System.Xml.Linq;

namespace XRay.Office.Ooxml.OfficeMath;

/// <summary>
/// Reads a formula on one line: the characters it states and the characters it generates, in reading order.
/// </summary>
/// <remarks>
/// <para>
/// OMML states a formula structurally: a fraction is a <c>m:f</c> holding a numerator and a denominator and
/// nothing says "draw a rule between them", a radical is a <c>m:rad</c> and nothing says <c>U+221A</c>, a
/// delimiter pair is a <c>m:d</c> whose brackets live in <em>attributes</em>. So a reader that takes only the
/// <c>m:t</c> leaves reads <c>a1b2</c> for a fraction of two subscripted terms and <c>i=1nxi</c> for a sum.
/// Measured against 26.2.4.2 on a fifteen-construct ladder
/// (<c>tests/corpus/features/words-formula-complexity.docx</c>): fifteen of fifteen wrong without the
/// generated marks.
/// </para>
/// <para>
/// The defaults are the specification's and each costs a formula when it is missed: a <c>m:d</c> with no
/// <c>m:begChr</c> is a parenthesis rather than nothing, an <c>m:nary</c> with no <c>m:chr</c> is an integral
/// rather than nothing.
/// </para>
/// </remarks>
public sealed class OfficeMathLine
{
    /// <summary>How deep a formula is followed; it is untrusted input and this recurses.</summary>
    private const int MaxDepth = 64;

    private readonly Action<string> _text;
    private readonly Action<XElement, Action> _run;
    private readonly Action<bool, Action> _script;

    private OfficeMathLine(
        Action<string> text, Action<XElement, Action> run, Action<bool, Action> script)
    {
        _text = text;
        _run = run;
        _script = script;
    }

    /// <summary>Writes a formula.</summary>
    /// <param name="formula">An <c>m:oMath</c> or <c>m:oMathPara</c>, or any element inside one.</param>
    /// <param name="text">Takes each piece of text.</param>
    /// <param name="run">Takes an <c>m:r</c>, for its formatting, and writes its content by calling back.</param>
    /// <param name="script">
    /// Writes a script — a subscript, a superscript, a radical's degree or an n-ary's limit — by calling back.
    /// True for a lowered one.
    /// </param>
    public static void Write(
        XElement formula, Action<string> text, Action<XElement, Action> run, Action<bool, Action> script)
    {
        ArgumentNullException.ThrowIfNull(formula);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(script);

        new OfficeMathLine(text, run, script).Element(formula, 0);
    }

    private void Element(XElement element, int depth)
    {
        if (depth > MaxDepth) return;

        switch (element.Name.LocalName)
        {
            // Properties and the control run that carries a construct's own formatting. Neither is
            // drawn, and `m:ctrlPr` holds a `w:rPr` that would otherwise be read as a run's.
            case "argPr" or "ctrlPr" or "accPr" or "barPr" or "boxPr" or "dPr" or "eqArrPr"
                or "fPr" or "funcPr" or "groupChrPr" or "limLowPr" or "limUppPr" or "mPr"
                or "mcPr" or "mcs" or "mc" or "naryPr" or "phantPr" or "radPr" or "sPrePr"
                or "sSubPr" or "sSubSupPr" or "sSupPr" or "oMathParaPr":
                return;

            case "t":
                _text(element.Value);
                return;

            case "r":
                // `m:r` carries a `w:rPr` exactly as `w:r` does.
                _run(element, () => Children(element, depth));
                return;

            case "sSub":
                Child(element, "e", depth);
                Script(element, "sub", isSubscript: true, depth);
                return;

            case "sSup":
                Child(element, "e", depth);
                Script(element, "sup", isSubscript: false, depth);
                return;

            case "sSubSup":
                Child(element, "e", depth);
                Script(element, "sub", isSubscript: true, depth);
                Script(element, "sup", isSubscript: false, depth);
                return;

            case "sPre":
                // A pre-script states its scripts before the base and draws them to its left.
                Script(element, "sub", isSubscript: true, depth);
                Script(element, "sup", isSubscript: false, depth);
                Child(element, "e", depth);
                return;

            case "f":
                // Until there is a box model to stack them in, a fraction reads as a solidus. The
                // *height* the reference gives it is reserved regardless — see `OfficeMathBox`.
                Child(element, "num", depth);
                _text("/");
                Child(element, "den", depth);
                return;

            case "rad":
            {
                if (!Flag(Property(element, "radPr"), "degHide"))
                {
                    Script(element, "deg", isSubscript: false, depth);
                }

                _text("√");
                Child(element, "e", depth);
                return;
            }

            case "nary":
            {
                XElement? properties = Property(element, "naryPr");
                _text(Value(properties, "chr") is { Length: > 0 } sign ? sign : "\u222B");
                if (!Flag(properties, "subHide"))
                {
                    Script(element, "sub", isSubscript: true, depth);
                }

                if (!Flag(properties, "supHide"))
                {
                    Script(element, "sup", isSubscript: false, depth);
                }

                Child(element, "e", depth);
                return;
            }

            case "d":
            {
                // The brackets are attributes rather than elements, and their defaults are real: a
                // `m:d` stating nothing is a parenthesised group, not a bare one.
                XElement? properties = Property(element, "dPr");
                _text(Delimiter(properties, "begChr", "("));

                bool first = true;
                foreach (XElement argument in element.Elements())
                {
                    if (argument.Name.LocalName != "e") continue;
                    if (!first) _text(Delimiter(properties, "sepChr", "|"));
                    Element(argument, depth + 1);
                    first = false;
                }

                _text(Delimiter(properties, "endChr", ")"));
                return;
            }

            case "func":
                Child(element, "fName", depth);
                Child(element, "e", depth);
                return;

            case "acc":
                // The accent follows its base as a combining mark, which is where Unicode puts it.
                Child(element, "e", depth);
                _text(Value(Property(element, "accPr"), "chr") is { Length: > 0 } accent
                    ? accent
                    : "̂");
                return;

            case "limLow":
                Child(element, "e", depth);
                Script(element, "lim", isSubscript: true, depth);
                return;

            case "limUpp":
                Child(element, "e", depth);
                Script(element, "lim", isSubscript: false, depth);
                return;

            case "m":
                // A matrix reads row by row: cells separated by a space, rows by a line break, which
                // is what a one-dimensional rendering of a grid can honestly offer.
                foreach (XElement row in element.Elements())
                {
                    if (row.Name.LocalName != "mr") continue;

                    bool opening = true;
                    foreach (XElement cell in row.Elements())
                    {
                        if (cell.Name.LocalName != "e") continue;
                        if (!opening) _text(" ");
                        Element(cell, depth + 1);
                        opening = false;
                    }

                    _text("\n");
                }

                return;

            default:
                Children(element, depth);
                return;
        }
    }

    private void Children(XElement element, int depth)
    {
        foreach (XElement child in element.Elements())
        {
            // A `w:` element inside a formula — the `w:rPr` of an `m:r` is the common one — is not its text.
            if (child.Name.NamespaceName == OoxmlNamespaces.OfficeMath) Element(child, depth + 1);
        }
    }

    private void Child(XElement element, string name, int depth)
    {
        if (Property(element, name) is { } child) Element(child, depth + 1);
    }

    private void Script(XElement element, string name, bool isSubscript, int depth)
    {
        if (Property(element, name) is { } content) _script(isSubscript, () => Element(content, depth + 1));
    }

    /// <summary>A delimiter character stated on <c>m:dPr</c>, or the specification's default.</summary>
    private static string Delimiter(XElement? properties, string name, string fallback)
        => Value(properties, name) is { Length: > 0 } stated ? stated : fallback;

    /// <summary>
    /// The <c>m:val</c> of a formula property's named child, or null.
    /// </summary>
    /// <remarks>
    /// <strong>Not WordprocessingML's own lookup.</strong> That resolves the child and the attribute in
    /// the WordprocessingML namespace, and a formula states both in its own: <c>&lt;m:chr
    /// m:val="∑"/&gt;</c>. Asking the `w:` question of an `m:` element does not fail — it answers
    /// null, which every caller here reads as "not stated" and replaces with a default. Measured:
    /// the ladder fixture's summation drew <c>∫</c>, because `m:naryPr/m:chr` was invisible and the
    /// n-ary default is the integral.
    /// </remarks>
    private static string? Value(XElement? element, string name)
    {
        if (element is null) return null;

        XElement? child = element.Element(XName.Get(name, OoxmlNamespaces.OfficeMath));
        return child?.Attribute(XName.Get("val", OoxmlNamespaces.OfficeMath))?.Value;
    }

    /// <summary>A formula element's named child, in the math namespace.</summary>
    private static XElement? Property(XElement? element, string name)
        => element?.Element(XName.Get(name, OoxmlNamespaces.OfficeMath));

    /// <summary>True when a formula property's named flag is on.</summary>
    /// <remarks>
    /// An OMML boolean is on when it is present and its <c>m:val</c> is not a false token — the
    /// same three-valued shape <c>w:val</c> has, so a bare <c>&lt;m:degHide/&gt;</c> means hidden.
    /// </remarks>
    private static bool Flag(XElement? element, string name)
    {
        if (element is null) return false;

        XElement? child = element.Element(XName.Get(name, OoxmlNamespaces.OfficeMath));
        if (child is null) return false;

        string? value = child.Attribute(XName.Get("val", OoxmlNamespaces.OfficeMath))?.Value;
        return value is not ("0" or "false" or "off");
    }
}
