using System.Globalization;

using XRay.Office.Core.Threading;

namespace XRay.Office.Vector.Formulas;

/// <summary>
/// Reads the formula language of LibreOffice Math into a tree: <c>SmParser5</c>
/// (<c>starmath/source/parse5.cxx</c>).
/// </summary>
/// <remarks>
/// What cannot be read becomes a red mark in the tree, as in the original, so a formula with one odd part
/// still draws the rest. A text nested past <see cref="MaximumDepth"/> is given up as a whole:
/// <see cref="Parse"/> answers null.
/// </remarks>
internal sealed class FormulaParser
{
    /// <summary>How deep the text may nest: <c>DEPTH_LIMIT</c>, which bounds the grammar's recursion.</summary>
    /// <remarks>
    /// The original counts grammar functions; here each counts too, and a brace passes through about eight.
    /// </remarks>
    private const int MaximumDepth = FormulaNode.MaximumDepth;

    private readonly FormulaLexer _lexer;
    private int _depth;

    private FormulaParser(string text) => _lexer = new FormulaLexer(text);

    /// <summary>Thrown inside the parser when the text nests too deeply; never leaves it.</summary>
    private sealed class DepthException : Exception;

    private ref struct Guard(FormulaParser parser)
    {
        public readonly void Dispose() => parser._depth--;
    }

    private FormulaToken Token => _lexer.Current;

    /// <summary>Parses a formula, or answers null for one nested past the limit.</summary>
    public static FormulaTableNode? Parse(string text)
    {
        FormulaParser parser = new(text);
        try
        {
            parser._lexer.Next();
            return parser.DoTable();
        }
        catch (DepthException)
        {
            return null;
        }
    }

    private Guard Enter()
    {
        OfficeOperation.Poll();
        if (++_depth > MaximumDepth) throw new DepthException();
        return new Guard(this);
    }

    private static T With<T>(T node, params FormulaNode?[] children) where T : FormulaNode
    {
        node.Children = children;
        return node;
    }

    private FormulaTableNode DoTable()
    {
        using Guard guard = Enter();
        List<FormulaNode> lines = [DoLine()];
        while (_lexer.Is(FormulaTokenType.Newline))
        {
            _lexer.Next();
            lines.Add(DoLine());
        }

        return With(new FormulaTableNode(Token), [.. lines]);
    }

    private FormulaNode DoAlign(bool extraSpaces = true)
    {
        using Guard guard = Enter();
        FormulaAlignNode? align = null;
        if (_lexer.Is(FormulaTokenGroups.Align))
        {
            align = new FormulaAlignNode(Token);
            _lexer.Next();
            if (_lexer.Is(FormulaTokenGroups.Align)) return DoError();
        }

        FormulaNode body = DoExpression(extraSpaces);
        return align is null ? body : With(align, body);
    }

    private FormulaLineNode DoLine()
    {
        using Guard guard = Enter();
        List<FormulaNode> parts = [];
        bool AtEnd() => _lexer.Is(FormulaTokenType.End) || _lexer.Is(FormulaTokenType.Newline);

        if (!AtEnd()) parts.Add(DoAlign());
        while (!AtEnd()) parts.Add(DoExpression());
        if (parts.Count == 0) parts.Add(new FormulaLineNode(new FormulaToken(FormulaTokenType.Newline, "", ""), true));

        return With(new FormulaLineNode(Token, false), [.. parts]);
    }

    private FormulaNode DoExpression(bool extraSpaces = true)
    {
        using Guard guard = Enter();
        FormulaNode first = DoRelation();
        if (Token.Level < 4) return first;

        List<FormulaNode> parts = [first];
        while (Token.Level >= 4) parts.Add(DoRelation());
        return With(new FormulaLineNode(Token, true) { UsesExtraSpaces = extraSpaces }, [.. parts]);
    }

    private FormulaNode DoRelation()
    {
        using Guard guard = Enter();
        return DoChain(FormulaTokenGroups.Relation, DoSum);
    }

    private FormulaNode DoSum()
    {
        using Guard guard = Enter();
        return DoChain(FormulaTokenGroups.Sum, DoProduct);
    }

    private FormulaNode DoChain(FormulaTokenGroups groups, Func<FormulaNode> operand)
    {
        int depth = _depth;
        FormulaNode first = operand();
        while (_lexer.Is(groups))
        {
            // The tree deepens to the left with every operator, so each counts as a level.
            if (++_depth > MaximumDepth) throw new DepthException();
            FormulaBinaryNode node = new(Token);
            FormulaNode sign = DoOperatorSign();
            first = With(node, first, sign, operand());
        }

        _depth = depth;
        return first;
    }

    private FormulaNode DoProduct()
    {
        using Guard guard = Enter();
        FormulaNode first = DoPower();
        for (int count = 0; _lexer.Is(FormulaTokenGroups.Product); count++)
        {
            if (_depth + count > MaximumDepth) throw new DepthException();

            FormulaToken token = Token;
            switch (token.Type)
            {
                case FormulaTokenType.Over:
                    _lexer.Next();
                    first = With(new FormulaFractionNode(token), first, new FormulaBarNode(token), DoPower());
                    break;

                case FormulaTokenType.Boper:
                    _lexer.Next();
                    FormulaNode custom = DoNamedOperator();
                    first = With(new FormulaBinaryNode(token), first, custom, DoPower());
                    break;

                case FormulaTokenType.Overbrace or FormulaTokenType.Underbrace:
                    _lexer.Next();
                    first = With(new FormulaVerticalBraceNode(token), first, new FormulaSignNode(token), DoPower());
                    break;

                case FormulaTokenType.Wideslash or FormulaTokenType.Widebackslash:
                    _lexer.Next();
                    first = With(
                        new FormulaDiagonalNode(token, token.Type == FormulaTokenType.Wideslash),
                        first,
                        DoPower(),
                        new FormulaDiagonalLineNode(token));
                    break;

                default:
                    FormulaNode sign = DoOperatorSign();
                    first = With(new FormulaBinaryNode(token), first, sign, DoPower());
                    break;
            }
        }

        return first;
    }

    private FormulaScriptNode DoScripts(FormulaTokenGroups group, FormulaNode body)
    {
        using Guard guard = Enter();
        FormulaScriptNode node = new(Token);
        FormulaNode?[] children = new FormulaNode?[7];
        children[0] = body;

        while (_lexer.Is(group))
        {
            FormulaTokenType type = Token.Type;
            FormulaScript place = type switch
            {
                FormulaTokenType.Rsub => FormulaScript.RightSub,
                FormulaTokenType.Rsup => FormulaScript.RightSup,
                FormulaTokenType.From or FormulaTokenType.Csub => FormulaScript.LowerLimit,
                FormulaTokenType.To or FormulaTokenType.Csup => FormulaScript.UpperLimit,
                FormulaTokenType.Lsub => FormulaScript.LeftSub,
                _ => FormulaScript.LeftSup,
            };

            int index = (int)place + 1;
            FormulaNode? error = children[index] is null ? null : DoError();
            if (error is null) _lexer.Next();

            FormulaNode script = type is FormulaTokenType.From or FormulaTokenType.To ? DoRelation() : DoTerm(true);
            children[index] = error ?? script;
        }

        return With(node, children);
    }

    private FormulaScriptNode DoEvaluateLimits(FormulaNode body)
    {
        using Guard guard = Enter();
        FormulaScriptNode node = new(Token with { Type = FormulaTokenType.Evaluate });
        FormulaNode?[] children = new FormulaNode?[7];
        children[0] = body;

        while (_lexer.Is(FormulaTokenGroups.Limit))
        {
            int index = 1 + (int)(Token.Type == FormulaTokenType.From ? FormulaScript.RightSub : FormulaScript.RightSup);
            FormulaNode? error = children[index] is null ? null : DoError();
            if (error is null) _lexer.Next();

            FormulaNode script = DoTerm(true);
            children[index] = error ?? script;
        }

        return With(node, children);
    }

    private FormulaNode DoOperatorSign()
    {
        using Guard guard = Enter();
        FormulaSignNode sign = new(Token);
        _lexer.Next();
        return Token.Groups == FormulaTokenGroups.Power ? DoScripts(FormulaTokenGroups.Power, sign) : sign;
    }

    private FormulaNode DoPower()
    {
        using Guard guard = Enter();
        FormulaNode term = DoTerm(false);
        return Token.Groups == FormulaTokenGroups.Power ? DoScripts(FormulaTokenGroups.Power, term) : term;
    }

    private FormulaBlankNode DoBlank()
    {
        using Guard guard = Enter();
        FormulaBlankNode blank = new(Token);
        do
        {
            blank.Count = Math.Min(blank.Count + (_lexer.Is(FormulaTokenType.Blank) ? 4 : 1), 100_000);
            _lexer.Next();
        }
        while (_lexer.Is(FormulaTokenGroups.Blank));

        // Trailing blanks take no room: `IsIgnoreSpacesRight`, on by default.
        if (_lexer.Is(FormulaTokenType.Newline) || _lexer.Is(FormulaTokenType.End)) blank.Count = 0;
        return blank;
    }

    /// <summary>Makes a node of the current token and goes past it.</summary>
    private FormulaNode Leaf(FormulaNode node)
    {
        _lexer.Next();
        return node;
    }

    private FormulaNode DoTerm(bool groupsNumbers)
    {
        using Guard guard = Enter();
        FormulaToken token = Token;
        switch (token.Type)
        {
            case FormulaTokenType.Escape:
                return DoEscape();

            case FormulaTokenType.Nospace or FormulaTokenType.Lgroup:
                return DoGroup();

            case FormulaTokenType.Left:
                return DoBrace();

            case FormulaTokenType.Evaluate:
                return DoEvaluate();

            case FormulaTokenType.Blank or FormulaTokenType.Sblank:
                return DoBlank();

            case FormulaTokenType.Text:
                return Leaf(new FormulaTextNode(token, FormulaFontRole.Text));

            case FormulaTokenType.Character:
                return Leaf(new FormulaTextNode(token, FormulaFontRole.Variable));

            case FormulaTokenType.Ident or FormulaTokenType.Number:
                return DoIdentifier(groupsNumbers);

            case FormulaTokenType.Leftarrow or FormulaTokenType.Rightarrow or FormulaTokenType.Uparrow
                or FormulaTokenType.Downarrow or FormulaTokenType.Circ or FormulaTokenType.Drarrow
                or FormulaTokenType.Dlarrow or FormulaTokenType.Dlrarrow or FormulaTokenType.Exists
                or FormulaTokenType.Notexists or FormulaTokenType.Forall or FormulaTokenType.Partial
                or FormulaTokenType.Nabla or FormulaTokenType.Laplace or FormulaTokenType.Fourier
                or FormulaTokenType.Toward or FormulaTokenType.Dotsaxis or FormulaTokenType.Dotsdiag
                or FormulaTokenType.Dotsdown or FormulaTokenType.Dotslow or FormulaTokenType.Dotsup
                or FormulaTokenType.Dotsvert
                or FormulaTokenType.Setn or FormulaTokenType.Setz or FormulaTokenType.Setq
                or FormulaTokenType.Setr or FormulaTokenType.Setc or FormulaTokenType.Hbar
                or FormulaTokenType.Lambdabar or FormulaTokenType.Backepsilon or FormulaTokenType.Aleph
                or FormulaTokenType.Im or FormulaTokenType.Re or FormulaTokenType.Wp
                or FormulaTokenType.Emptyset or FormulaTokenType.Infinity:
                return Leaf(new FormulaSignNode(token));

            case FormulaTokenType.Place:
                return Leaf(new FormulaPlaceNode(token));

            case FormulaTokenType.Special:
                return Leaf(new FormulaSymbolNode(token, isOperator: false));

            case FormulaTokenType.Binom:
                _lexer.Next();
                FormulaNode upper = DoSum();
                return With(new FormulaTableNode(token), upper, DoSum());

            case FormulaTokenType.Frac:
                _lexer.Next();
                FormulaNode numerator = DoSum();
                return With(new FormulaFractionNode(token), numerator, new FormulaBarNode(token), DoSum());

            case FormulaTokenType.Stack:
                return DoStack();

            case FormulaTokenType.Matrix:
                return DoMatrix();

            case FormulaTokenType.Hex:
                _lexer.NextSize();
                return _lexer.Is(FormulaTokenType.Hex)
                    ? Leaf(new FormulaTextNode(Token, FormulaFontRole.Number))
                    : DoError();
        }

        if (_lexer.Is(FormulaTokenGroups.LBrace)) return DoBrace();
        if (_lexer.Is(FormulaTokenGroups.Oper)) return DoOperator();
        if (_lexer.Is(FormulaTokenGroups.UnOper)) return DoUnary();
        if (_lexer.Is(FormulaTokenGroups.Attribute | FormulaTokenGroups.FontAttr)) return DoAttributes();
        return _lexer.Is(FormulaTokenGroups.Function) ? DoFunction() : DoError();
    }

    private FormulaNode DoGroup()
    {
        bool isCompact = _lexer.Is(FormulaTokenType.Nospace);
        if (isCompact) _lexer.Next();
        if (!_lexer.Is(FormulaTokenType.Lgroup)) return DoTerm(false);

        _lexer.Next();
        if (_lexer.Is(FormulaTokenType.Rgroup)) return Leaf(new FormulaLineNode(Token, true));

        FormulaNode body = DoAlign(!isCompact);
        if (_lexer.Is(FormulaTokenType.Rgroup)) return Leaf(body);

        FormulaLineNode line = new(Token, true);
        return With(line, body, DoError());
    }

    /// <summary>
    /// A name or a number. As a script, everything written against it without a space belongs to it, so
    /// that <c>x_12a</c> lowers all three.
    /// </summary>
    private FormulaNode DoIdentifier(bool groupsNumbers)
    {
        static FormulaTextNode Node(FormulaToken token) => new(
            token, token.Type == FormulaTokenType.Number ? FormulaFontRole.Number : FormulaFontRole.Variable);

        FormulaTextNode first = Node(Token);
        if (!groupsNumbers) return Leaf(first);

        List<FormulaNode> parts = [first];
        bool isPast = false;
        while (_lexer.IsJoined)
        {
            _lexer.Next();
            if (Token.Type is not (FormulaTokenType.Number or FormulaTokenType.Ident))
            {
                isPast = true;
                break;
            }

            parts.Add(Node(Token));
        }

        if (!isPast) _lexer.Next();
        return parts.Count == 1
            ? first
            : With(new FormulaLineNode(new FormulaToken(FormulaTokenType.Unknown, "", ""), true), [.. parts]);
    }

    private FormulaNode DoAttributes()
    {
        Stack<FormulaNode> attributes = [];
        while (_lexer.Is(FormulaTokenGroups.Attribute | FormulaTokenGroups.FontAttr))
        {
            if (_depth + attributes.Count > MaximumDepth) throw new DepthException();
            attributes.Push(_lexer.Is(FormulaTokenGroups.Attribute) ? DoAttribute() : DoFontAttribute());
        }

        FormulaNode body = DoPower();
        while (attributes.TryPop(out FormulaNode? attribute))
        {
            // `SetSubNodes(nullptr, body)` keeps the ornament and puts the body in the second place.
            attribute.Children = [attribute.Children.Length > 0 ? attribute.Children[0] : null, body];
            body = attribute;
        }

        return body;
    }

    private FormulaNode DoEscape()
    {
        _lexer.Next();
        return Token.Type is FormulaTokenType.Lparent or FormulaTokenType.Rparent or FormulaTokenType.Lbracket
            or FormulaTokenType.Rbracket or FormulaTokenType.Ldbracket or FormulaTokenType.Rdbracket
            or FormulaTokenType.Lbrace or FormulaTokenType.Lgroup or FormulaTokenType.Rbrace
            or FormulaTokenType.Rgroup or FormulaTokenType.Langle or FormulaTokenType.Rangle
            or FormulaTokenType.Lceil or FormulaTokenType.Rceil or FormulaTokenType.Lfloor
            or FormulaTokenType.Rfloor or FormulaTokenType.Lline or FormulaTokenType.Rline
            or FormulaTokenType.Ldline or FormulaTokenType.Rdline
                ? Leaf(new FormulaSignNode(Token))
                : DoError();
    }

    private FormulaOperatorNode DoOperator()
    {
        using Guard guard = Enter();
        FormulaOperatorNode node = new(Token);
        FormulaNode sign = DoOperatorName();
        if (Token.Groups is FormulaTokenGroups.Limit or FormulaTokenGroups.Power) sign = DoScripts(Token.Groups, sign);
        return With(node, sign, DoPower());
    }

    private FormulaNode DoOperatorName()
    {
        switch (Token.Type)
        {
            case FormulaTokenType.Lim or FormulaTokenType.Limsup or FormulaTokenType.Liminf
                or FormulaTokenType.Hadd or FormulaTokenType.Naha:
                string name = Token.Text switch
                {
                    "limsup" => "lim sup",
                    "liminf" => "lim inf",
                    _ => _lexer.Is(FormulaTokenType.Hadd) ? char.ConvertFromUtf32(0x1EEF1) : Token.Text,
                };
                return Leaf(new FormulaTextNode(Token with { Text = name }, FormulaFontRole.Function));

            case FormulaTokenType.Oper:
                _lexer.Next();

                // A bare sign is set like the built-in operators. The original takes a `%name` only.
                return _lexer.Is(FormulaTokenType.Character)
                    ? Leaf(new FormulaSignNode(Token with { Symbol = Token.Text }))
                    : DoNamedOperator();

            default:
                return Leaf(new FormulaSignNode(Token));
        }
    }

    private FormulaNode DoUnary()
    {
        using Guard guard = Enter();
        FormulaToken token = Token;
        switch (token.Type)
        {
            case FormulaTokenType.Abs:
                _lexer.Next();
                FormulaToken line = token with { Symbol = "|" };
                return With(
                    new FormulaBraceNode(token) { Scale = FormulaScale.Height },
                    new FormulaSignNode(line),
                    DoPower(),
                    new FormulaSignNode(line));

            case FormulaTokenType.Sqrt or FormulaTokenType.Nroot:
                _lexer.Next();
                FormulaNode? index = token.Type == FormulaTokenType.Nroot ? DoPower() : null;
                return With(new FormulaRootNode(token), index, new FormulaRootSignNode(token), DoPower());

            case FormulaTokenType.Uoper:
                _lexer.Next();
                FormulaNode custom = DoNamedOperator();
                return With(new FormulaUnaryNode(token), custom, DoPower());

            default:
                FormulaNode sign = DoOperatorSign();
                FormulaNode body = DoPower();
                return token.Type == FormulaTokenType.Fact
                    ? With(new FormulaUnaryNode(token), body, sign)
                    : With(new FormulaUnaryNode(token), sign, body);
        }
    }

    private FormulaNode DoAttribute()
    {
        FormulaToken token = Token;
        bool isBar = token.Type is FormulaTokenType.Underline or FormulaTokenType.Overline or FormulaTokenType.Overstrike;
        bool isWide = isBar || token.Type is FormulaTokenType.Widevec or FormulaTokenType.Widelvec
            or FormulaTokenType.Wideharpoon or FormulaTokenType.Widelharpoon or FormulaTokenType.Widehat
            or FormulaTokenType.Widetilde;

        FormulaNode ornament = isBar ? new FormulaBarNode(token) : new FormulaSignNode(token);
        return Leaf(With(
            new FormulaAttributeNode(token) { Scale = isWide ? FormulaScale.Width : FormulaScale.None }, ornament));
    }

    private FormulaNode DoFontAttribute() => Token.Type switch
    {
        FormulaTokenType.Size => DoFontSize(),
        FormulaTokenType.Font => DoFont(),
        FormulaTokenType.Color => DoColour(),
        _ => Leaf(new FormulaFontNode(Token)),
    };

    private FormulaNode DoColour()
    {
        _lexer.NextColour();
        if (_lexer.Is(FormulaTokenType.Dvipsnamescol)) _lexer.NextColour();
        if (!_lexer.Is(FormulaTokenGroups.Color)) return DoError();

        FormulaToken token = Token;
        uint colour = token.Colour;
        if (token.Type is FormulaTokenType.Rgb or FormulaTokenType.Rgba)
        {
            colour = 0;
            for (int i = 0; i < (token.Type == FormulaTokenType.Rgb ? 3 : 4); i++)
            {
                _lexer.NextSize();
                if (!uint.TryParse(Token.Text, NumberStyles.None, CultureInfo.InvariantCulture, out uint part) || part > 255)
                    return DoError();
                if (i < 3) colour = (colour << 8) | part;
            }
        }
        else if (token.Type == FormulaTokenType.Hex)
        {
            _lexer.NextSize();
            if (!uint.TryParse(Token.Text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out colour))
                return DoError();
        }

        return Leaf(new FormulaFontNode(token with { Colour = colour & 0xFFFFFF, Groups = FormulaTokenGroups.Color }));
    }

    private FormulaNode DoFont()
    {
        FormulaToken token;
        do
        {
            _lexer.Next();
            if (!_lexer.Is(FormulaTokenGroups.Font)) return DoError();
            token = Token;
            _lexer.Next();
        }
        while (_lexer.Is(FormulaTokenType.Font));

        return new FormulaFontNode(token);
    }

    private FormulaNode DoFontSize()
    {
        FormulaFontNode node = new(Token);
        _lexer.NextSize();
        FormulaSizeChange? change = Token.Type switch
        {
            FormulaTokenType.Hex => FormulaSizeChange.Absolute,
            FormulaTokenType.Plus => FormulaSizeChange.Plus,
            FormulaTokenType.Minus => FormulaSizeChange.Minus,
            FormulaTokenType.Multiply => FormulaSizeChange.Multiply,
            FormulaTokenType.Divideby => FormulaSizeChange.Divide,
            _ => null,
        };
        if (change is not { } known) return DoError();

        if (known != FormulaSizeChange.Absolute) _lexer.NextSize();
        if (!_lexer.Is(FormulaTokenType.Hex)
            || !double.TryParse(Token.Text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double size))
        {
            return DoError();
        }

        node.Size = Math.Min(size, 10_000);
        node.Change = known;
        return Leaf(node);
    }

    private FormulaNode DoBrace()
    {
        using Guard guard = Enter();
        bool scales = _lexer.Is(FormulaTokenType.Left);
        FormulaBraceNode node = new(Token) { Scale = scales ? FormulaScale.Height : FormulaScale.None };
        const FormulaTokenGroups Bracket = FormulaTokenGroups.LBrace | FormulaTokenGroups.RBrace;

        if (scales)
        {
            _lexer.Next();
            if (!_lexer.Is(Bracket)) return DoError();
        }

        FormulaSignNode left = new(Token);
        _lexer.Next();
        FormulaBraceBodyNode body = DoBraceBody(scales);

        if (scales)
        {
            if (!_lexer.Is(FormulaTokenType.Right)) return DoError();
            _lexer.Next();
            if (!_lexer.Is(Bracket)) return DoError();
        }
        else if (Token.Type != ClosingOf(left.Token.Type))
        {
            return DoError();
        }

        FormulaSignNode right = new(Token);
        _lexer.Next();
        return With(node, left, body, right);
    }

    private static FormulaTokenType ClosingOf(FormulaTokenType type) => type switch
    {
        FormulaTokenType.Lparent => FormulaTokenType.Rparent,
        FormulaTokenType.Lbracket => FormulaTokenType.Rbracket,
        FormulaTokenType.Lbrace => FormulaTokenType.Rbrace,
        FormulaTokenType.Ldbracket => FormulaTokenType.Rdbracket,
        FormulaTokenType.Lline => FormulaTokenType.Rline,
        FormulaTokenType.Ldline => FormulaTokenType.Rdline,
        FormulaTokenType.Langle => FormulaTokenType.Rangle,
        FormulaTokenType.Lfloor => FormulaTokenType.Rfloor,
        FormulaTokenType.Lceil => FormulaTokenType.Rceil,
        FormulaTokenType.Lrline or FormulaTokenType.Lrdline => type,
        _ => FormulaTokenType.Unknown,
    };

    private FormulaBraceBodyNode DoBraceBody(bool scales)
    {
        using Guard guard = Enter();
        FormulaBraceBodyNode node = new(Token) { Scale = scales ? FormulaScale.Height : FormulaScale.None };
        bool AtClose() => scales ? _lexer.Is(FormulaTokenType.Right) : _lexer.Is(FormulaTokenGroups.RBrace);

        List<FormulaNode> parts = [];
        do
        {
            if (_lexer.Is(FormulaTokenType.Mline))
            {
                parts.Add(Leaf(new FormulaSignNode(Token)));
            }
            else if (!AtClose())
            {
                parts.Add(DoAlign());
                if (!_lexer.Is(FormulaTokenType.Mline) && !AtClose()) parts.Add(DoError());
            }
        }
        while (!_lexer.Is(FormulaTokenType.End) && !AtClose());

        return With(node, [.. parts]);
    }

    private FormulaNode DoEvaluate()
    {
        using Guard guard = Enter();
        FormulaBraceNode node = new(Token) { Scale = FormulaScale.Height };
        _lexer.Next();
        FormulaNode body = DoPower();
        With(
            node,
            new FormulaSignNode(new FormulaToken(FormulaTokenType.None, "", "", FormulaTokenGroups.LBrace, 5)),
            body,
            new FormulaSignNode(new FormulaToken(FormulaTokenType.Rline, "|", "evaluate", FormulaTokenGroups.RBrace, 5)));
        return Token.Groups == FormulaTokenGroups.Limit ? DoEvaluateLimits(node) : node;
    }

    private FormulaNode DoFunction()
    {
        if (_lexer.Is(FormulaTokenType.Func)) _lexer.Next();
        return Leaf(new FormulaTextNode(
            Token with { Groups = FormulaTokenGroups.Function, Type = FormulaTokenType.Func }, FormulaFontRole.Function));
    }

    private FormulaNode DoNamedOperator() => Leaf(new FormulaSymbolNode(Token, isOperator: true));

    private FormulaNode DoStack()
    {
        using Guard guard = Enter();
        FormulaTableNode node = new(Token);
        _lexer.Next();
        if (!_lexer.Is(FormulaTokenType.Lgroup)) return DoError();

        List<FormulaNode> lines = [];
        do
        {
            _lexer.Next();
            lines.Add(DoAlign());
        }
        while (_lexer.Is(FormulaTokenType.Pound));

        if (_lexer.Is(FormulaTokenType.Rgroup)) _lexer.Next();
        else lines.Add(DoError());

        return With(node, [.. lines]);
    }

    private FormulaNode DoMatrix()
    {
        using Guard guard = Enter();
        FormulaToken token = Token;
        _lexer.Next();
        if (!_lexer.Is(FormulaTokenType.Lgroup)) return DoError();

        List<FormulaNode> cells = [];
        do
        {
            _lexer.Next();
            cells.Add(DoAlign());
        }
        while (_lexer.Is(FormulaTokenType.Pound));

        int columns = cells.Count;
        int rows = 1;
        while (_lexer.Is(FormulaTokenType.Dpound))
        {
            _lexer.Next();

            // A short row is filled up to the first one's length, so a file may not ask for more cells than
            // it has characters by a large factor.
            if ((long)(rows + 1) * columns > MaximumCells) throw new DepthException();
            for (int i = 0; i < columns; i++)
            {
                FormulaNode cell = DoAlign();
                if (i < columns - 1)
                {
                    if (_lexer.Is(FormulaTokenType.Pound)) _lexer.Next();
                    else cell = DoError();
                }

                cells.Add(cell);
            }

            rows++;
        }

        if (_lexer.Is(FormulaTokenType.Rgroup)) _lexer.Next();
        else cells[^1] = DoError();

        return With(new FormulaMatrixNode(token, rows, columns), [.. cells]);
    }

    private const int MaximumCells = 100_000;

    private FormulaLineNode DoError()
    {
        FormulaToken token = Token with { Type = FormulaTokenType.Error };
        _lexer.Next();
        return With(new FormulaLineNode(token, true), new FormulaErrorNode(token));
    }
}
