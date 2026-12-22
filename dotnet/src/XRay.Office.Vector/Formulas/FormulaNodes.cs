using System.Text;

using XRay.Office.Core.Threading;

namespace XRay.Office.Vector.Formulas;

/// <summary>How a bracket or ornament follows its body: <c>SmScaleMode</c>.</summary>
internal enum FormulaScale { None, Width, Height }

/// <summary>How a <c>size</c> attribute's number is applied: <c>FontSizeType</c>.</summary>
internal enum FormulaSizeChange { Absolute, Plus, Minus, Multiply, Divide }

/// <summary>What an enclosing attribute may no longer change on a node: <c>FontChangeMask</c>.</summary>
[Flags]
internal enum FormulaFontLock
{
    None = 0,
    Face = 1,
    Size = 2,
    Bold = 4,
    Italic = 8,
    Colour = 16,
    Phantom = 32,
}

/// <summary>The font attributes: <c>FontAttribute</c>.</summary>
[Flags]
internal enum FormulaFontAttributes { None = 0, Bold = 1, Italic = 2 }

/// <summary>
/// A node of a formula: <c>SmNode</c> (<c>starmath/source/node.cxx</c>).
/// </summary>
/// <remarks>
/// The tree is laid out in two passes. <see cref="Prepare"/> gives every node its font, and
/// <see cref="Arrange"/> measures from the leaves upwards, each parent placing its children relative to
/// one of them.
/// </remarks>
internal abstract class FormulaNode(FormulaToken token)
{
    /// <summary>How deep a tree may nest: <c>DEPTH_LIMIT</c>, which the parser enforces.</summary>
    public const int MaximumDepth = 1024;

    private FormulaRect _rect;

    /// <summary>The token the node came from.</summary>
    public FormulaToken Token { get; set; } = token;

    /// <summary>The children. An absent one is null.</summary>
    public FormulaNode?[] Children { get; set; } = [];

    /// <summary>The node's box.</summary>
    public ref FormulaRect Rect => ref _rect;

    public FormulaFont Font { get; set; }
    public FormulaScale Scale { get; set; }
    public RectHorizontal Horizontal { get; private set; }
    public bool IsPhantom { get; private set; }
    protected FormulaFontLock Locks { get; set; }
    protected FormulaFontAttributes Attributes { get; set; }

    /// <summary>The node whose alignment decides how this one is aligned.</summary>
    public virtual FormulaNode LeftMost => Children.Length > 0 && Children[0] is { } first ? first.LeftMost : this;

    public virtual void Prepare(FormulaFormat format)
    {
        IsPhantom = false;
        Locks = FormulaFontLock.None;
        Attributes = FormulaFontAttributes.None;
        Horizontal = format.Alignment switch
        {
            < 0 => RectHorizontal.Left,
            0 => RectHorizontal.Center,
            _ => RectHorizontal.Right,
        };
        Font = FontOf(format, FormulaFontRole.Math) with { IsBold = false, IsItalic = false };

        foreach (FormulaNode? child in Children) child?.Prepare(format);
    }

    public abstract void Arrange(FormulaDevice device, FormulaFormat format);

    public virtual void AdaptToX(FormulaDevice device, long width)
    {
    }

    public virtual void AdaptToY(FormulaDevice device, long height)
    {
    }

    public void Move(FormulaPoint by)
    {
        if (by is { X: 0, Y: 0 }) return;

        _rect.Move(by);
        foreach (FormulaNode? child in Children) child?.Move(by);
    }

    public void MoveTo(FormulaPoint to) => Move(new FormulaPoint(to.X - _rect.Left, to.Y - _rect.Top));

    public void SetPhantom(bool phantom)
    {
        if ((Locks & FormulaFontLock.Phantom) == 0) IsPhantom = phantom;
        foreach (FormulaNode? child in Children) child?.SetPhantom(IsPhantom);
    }

    public void SetColour(uint colour)
    {
        if ((Locks & FormulaFontLock.Colour) == 0) Font = Font with { Colour = colour };
        foreach (FormulaNode? child in Children) child?.SetColour(colour);
    }

    public void SetAttribute(FormulaFontAttributes attribute, bool on)
    {
        FormulaFontLock locked = attribute == FormulaFontAttributes.Bold ? FormulaFontLock.Bold : FormulaFontLock.Italic;
        if ((Locks & locked) == 0) Attributes = on ? Attributes | attribute : Attributes & ~attribute;
        foreach (FormulaNode? child in Children) child?.SetAttribute(attribute, on);
    }

    public void SetFont(FormulaFont font)
    {
        if ((Locks & FormulaFontLock.Face) == 0) Font = font with { FrozenBorder = -1 };
        foreach (FormulaNode? child in Children) child?.SetFont(font);
    }

    /// <summary>Applies a <c>size</c> attribute, whose absolute numbers are points.</summary>
    public void SetFontSize(double size, FormulaSizeChange change)
    {
        if ((Locks & FormulaFontLock.Size) == 0)
        {
            const long Maximum = FormulaFormat.MaximumBaseHeight;
            long height = (long)Math.Clamp(size * 20, -Maximum, Maximum);
            double current = Font.Height;
            height = change switch
            {
                FormulaSizeChange.Absolute => height,
                FormulaSizeChange.Plus => Font.Height + height,
                FormulaSizeChange.Minus => Font.Height - height,
                FormulaSizeChange.Multiply => (long)Math.Clamp(current * size, 0, Maximum),
                _ => size != 0 ? (long)Math.Clamp(current / size, 0, Maximum) : Font.Height,
            };
            Font = Font.Sized(0, Math.Min(height, Maximum));
        }

        foreach (FormulaNode? child in Children) child?.SetFontSize(size, change);
    }

    /// <summary>Scales the fonts of the subtree.</summary>
    public void SetSize(double factor)
    {
        Font = Font.Scaled(factor);
        foreach (FormulaNode? child in Children) child?.SetSize(factor);
    }

    public void SetHorizontal(RectHorizontal horizontal, bool wholeTree = true)
    {
        Horizontal = horizontal;
        if (!wholeTree) return;
        foreach (FormulaNode? child in Children) child?.SetHorizontal(horizontal);
    }

    protected static FormulaFont FontOf(FormulaFormat format, FormulaFontRole role)
    {
        FormulaFontChoice choice = format.Font(role);
        return new FormulaFont(choice.Family, format.BaseHeight, IsBold: choice.IsBold, IsItalic: choice.IsItalic);
    }

    protected long Percent(FormulaFormat format, FormulaDistance distance) => Font.Height * format.Distance(distance) / 100;

    protected static double Fraction(FormulaFormat format, FormulaRelativeSize size) => format.Size(size) / 100.0;

    /// <summary>Puts the node's weight and slant on its font: <c>PrepareAttributes</c>.</summary>
    protected void ApplyAttributes() => Font = Font with
    {
        IsBold = (Attributes & FormulaFontAttributes.Bold) != 0,
        IsItalic = (Attributes & FormulaFontAttributes.Italic) != 0,
    };

    protected static FormulaRect BoxOf(FormulaDevice device, FormulaFormat? format, string text, in FormulaFont font)
    {
        OfficeOperation.Poll();
        return FormulaRect.Text(
            device.Measure(text, font),
            font.Height,
            font.Family.Equals(FormulaFormat.MathFamily, StringComparison.OrdinalIgnoreCase) && !IsMathLetter(text),
            format?.Distance(FormulaDistance.OrnamentSize) ?? 0,
            font.BorderWidth);
    }

    /// <summary>A letter-like sign, which keeps the box of a letter: <c>SmIsMathAlpha</c>.</summary>
    private static bool IsMathLetter(string text)
        => text.Length > 0
           && (text[0] is >= '\uE0AC' and <= '\uE0D4'
               || "\u2135\u2111\u211C\u2118\uE070\u2205\u2113\uE0D6\u2107\u2127\u210A\u210F\u019B\u2115\u2124\u211A\u211D\u2102\u2373\uE0A5\u2112\u2130\u2131"
                   .Contains(text[0], StringComparison.Ordinal));
}

/// <summary>Lines under each other: a formula, a <c>stack</c>, a <c>binom</c>. <c>SmTableNode</c>.</summary>
internal sealed class FormulaTableNode(FormulaToken token) : FormulaNode(token)
{
    /// <summary>Where the formula's own baseline is, from the same origin as its box.</summary>
    public long FormulaBaseline { get; private set; }

    public override FormulaNode LeftMost => this;

    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        long distance = Percent(format, FormulaDistance.Vertical);
        if (Children.Length < 1) return;

        long width = 0;
        foreach (FormulaNode? child in Children)
        {
            if (child is null) continue;
            child.Arrange(device, format);
            width = Math.Max(width, child.Rect.ItalicWidth);
        }

        Rect = FormulaRect.Box(width, 1);
        for (int i = 0; i < Children.Length; i++)
        {
            if (Children[i] is not { } child) continue;

            FormulaPoint at = child.Rect.AlignTo(Rect, RectSide.Bottom, child.LeftMost.Horizontal, RectVertical.Baseline);
            child.MoveTo(i > 0 ? at with { Y = at.Y + distance } : at);
            Rect.ExtendBy(child.Rect, Children.Length > 1 ? RectBaseline.None : RectBaseline.Arg);
        }

        if (Rect.HasBaseline)
        {
            FormulaBaseline = Rect.Baseline;
            return;
        }

        FormulaRect letter = BoxOf(device, format, "a", Font);
        FormulaBaseline = Rect.AlignM + letter.Baseline - letter.AlignM;
    }
}

/// <summary>Parts side by side. <c>SmLineNode</c>, and <c>SmExpressionNode</c> when it is part of a line.</summary>
internal sealed class FormulaLineNode(FormulaToken token, bool isExpression) : FormulaNode(token)
{
    /// <summary>False inside <c>nospace</c>.</summary>
    public bool UsesExtraSpaces { get; set; } = true;

    public override void Prepare(FormulaFormat format)
    {
        base.Prepare(format);
        Font = FontOf(format, FormulaFontRole.Variable);
        Locks |= FormulaFontLock.Face;
    }

    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        foreach (FormulaNode? child in Children) child?.Arrange(device, format);

        if (Children.Length < 1)
        {
            Rect = BoxOf(device, format, "a", Font);
            Rect.Width = 1;
            Rect.SetItalicSpaces(0, 0);
        }
        else
        {
            long distance = UsesExtraSpaces ? Percent(format, FormulaDistance.Horizontal) : 0;
            if (Children[0] is { } first) Rect = first.Rect;

            for (int i = 1; i < Children.Length; i++)
            {
                if (Children[i] is not { } child) continue;

                FormulaPoint at = child.Rect.AlignTo(Rect, RectSide.Right, RectHorizontal.Center, RectVertical.Baseline);
                child.MoveTo(at with { X = at.X + distance });
                Rect.ExtendBy(child.Rect, RectBaseline.Xor);
            }
        }

        if (isExpression) SetHorizontal(LeftMost.Horizontal, wholeTree: false);
    }
}

/// <summary>A sign before or after its operand. <c>SmUnHorNode</c>.</summary>
internal sealed class FormulaUnaryNode(FormulaToken token) : FormulaNode(token)
{
    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        bool isPostfix = Token.Type == FormulaTokenType.Fact;
        FormulaNode first = Children[0]!;
        FormulaNode second = Children[1]!;
        FormulaNode sign = isPostfix ? second : first;
        FormulaNode body = isPostfix ? first : second;

        sign.SetSize(Fraction(format, FormulaRelativeSize.Operator));
        sign.Arrange(device, format);
        body.Arrange(device, format);

        long distance = sign.Rect.Width * format.Distance(FormulaDistance.Horizontal) / 100;
        Rect = first.Rect;
        FormulaPoint at = second.Rect.AlignTo(Rect, RectSide.Right, RectHorizontal.Center, RectVertical.Baseline);
        second.MoveTo(at with { X = at.X + distance });
        Rect.ExtendBy(second.Rect, RectBaseline.Xor);
    }
}

/// <summary>An operator between two operands. <c>SmBinHorNode</c>.</summary>
internal sealed class FormulaBinaryNode(FormulaToken token) : FormulaNode(token)
{
    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        FormulaNode left = Children[0]!;
        FormulaNode sign = Children[1]!;
        FormulaNode right = Children[2]!;

        sign.SetSize(Fraction(format, FormulaRelativeSize.Operator));
        left.Arrange(device, format);
        sign.Arrange(device, format);
        right.Arrange(device, format);

        long distance = sign.Rect.Width * format.Distance(FormulaDistance.Horizontal) / 100;
        Rect = left.Rect;
        foreach (FormulaNode part in (ReadOnlySpan<FormulaNode>)[sign, right])
        {
            FormulaPoint at = part.Rect.AlignTo(Rect, RectSide.Right, RectHorizontal.Center, RectVertical.Baseline);
            part.MoveTo(at with { X = at.X + distance });
            Rect.ExtendBy(part.Rect, RectBaseline.Xor);
        }
    }
}

/// <summary>A fraction with a bar: numerator, bar, denominator. <c>SmBinVerNode</c>.</summary>
internal sealed class FormulaFractionNode(FormulaToken token) : FormulaNode(token)
{
    public override FormulaNode LeftMost => this;

    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        FormulaNode numerator = Children[0]!;
        FormulaNode bar = Children[1]!;
        FormulaNode denominator = Children[2]!;

        if (format.IsTextMode)
        {
            double fraction = Fraction(format, FormulaRelativeSize.Index);
            numerator.SetSize(fraction);
            bar.SetSize(fraction);
            denominator.SetSize(fraction);
        }

        numerator.Arrange(device, format);
        denominator.Arrange(device, format);

        long overhang = Percent(format, FormulaDistance.Fraction);
        long width = Math.Max(numerator.Rect.ItalicWidth, denominator.Rect.ItalicWidth);
        bar.AdaptToY(device, Percent(format, FormulaDistance.StrokeWidth));
        bar.AdaptToX(device, width + (2 * overhang));
        bar.Arrange(device, format);

        FormulaPoint at = numerator.Rect.AlignTo(
            bar.Rect, RectSide.Top, numerator.LeftMost.Horizontal, RectVertical.Baseline);
        long gap = format.IsTextMode ? 0 : Percent(format, FormulaDistance.Numerator);
        numerator.MoveTo(at with { Y = at.Y - gap });

        at = denominator.Rect.AlignTo(
            bar.Rect, RectSide.Bottom, denominator.LeftMost.Horizontal, RectVertical.Baseline);
        gap = format.IsTextMode ? 0 : Percent(format, FormulaDistance.Denominator);
        denominator.MoveTo(at with { Y = at.Y + gap });

        Rect = numerator.Rect;
        Rect.ExtendBy(denominator.Rect, RectBaseline.None);
        Rect.ExtendBy(bar.Rect, RectBaseline.None, bar.Rect.CenterY);
    }
}

/// <summary>A fraction with a slanted line: left, right, line. <c>SmBinDiagonalNode</c>.</summary>
internal sealed class FormulaDiagonalNode(FormulaToken token, bool ascending) : FormulaNode(token)
{
    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        FormulaNode left = Children[0]!;
        FormulaNode right = Children[1]!;
        FormulaNode line = Children[2]!;

        left.Arrange(device, format);
        right.Arrange(device, format);
        line.Arrange(device, format);

        // The line's own width is its thickness until it is given a size.
        long delta = ((FormulaDiagonalLineNode)line).Thickness * 8 / 10;
        long x = left.Rect.ItalicRight + delta + right.Rect.ItalicLeftSpace;
        long y = ascending ? left.Rect.Bottom + delta : left.Rect.Top - delta - right.Rect.Height;
        right.MoveTo(new FormulaPoint(x, y));

        long middle = ascending
            ? (left.Rect.Bottom + right.Rect.Top) / 2
            : (left.Rect.Top + right.Rect.Bottom) / 2;
        FormulaPoint centre = new((left.Rect.ItalicRight + right.Rect.ItalicLeft) / 2, middle);

        Rect = left.Rect;
        Rect.ExtendBy(right.Rect, RectBaseline.None);

        // Where the line through the centre at sixty degrees leaves the box.
        double slope = Math.Tan(Math.PI / 3) * (ascending ? -1 : 1);
        (long X, long Y) start = Leave(centre, slope, ascending ? Rect.Bottom : Rect.Top, Rect.ItalicLeft);
        (long X, long Y) end = Leave(centre, slope, ascending ? Rect.Top : Rect.Bottom, Rect.ItalicRight);

        long top = Math.Min(start.Y, end.Y);
        line.AdaptToY(device, Math.Abs(end.Y - start.Y) + 1);
        line.AdaptToX(device, end.X - start.X + 1);
        line.Arrange(device, format);
        line.MoveTo(new FormulaPoint(start.X, top));
        Rect.ExtendBy(line.Rect, RectBaseline.None, middle);
    }

    private static (long X, long Y) Leave(FormulaPoint centre, double slope, long edgeY, long edgeX)
    {
        long x = centre.X + (long)((edgeY - centre.Y) / slope);
        bool isLeft = edgeX <= centre.X;
        if (isLeft ? x >= edgeX : x <= edgeX) return (x, edgeY);
        return (edgeX, centre.Y + (long)((edgeX - centre.X) * slope));
    }
}

/// <summary>The six places round a body: <c>SmSubSup</c>, in the order they are laid out.</summary>
internal enum FormulaScript { LowerLimit, UpperLimit, RightSub, RightSup, LeftSub, LeftSup }

/// <summary>A body with scripts and limits. <c>SmSubSupNode</c>; child 0 is the body.</summary>
internal sealed class FormulaScriptNode(FormulaToken token) : FormulaNode(token)
{
    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        FormulaNode body = Children[0]!;
        long height = body.Font.Height;
        body.Arrange(device, format);
        Rect = body.Rect;

        // Scripts stay on their side of this line.
        long limit = FormulaRect.Between(Rect.AlignB, Rect.AlignT, 0.4);
        FormulaRect beside = body.Rect;

        for (int i = 0; i + 1 < Children.Length; i++)
        {
            if (Children[i + 1] is not { } script) continue;

            FormulaScript place = (FormulaScript)i;
            if (format.IsTextMode && (Token.Groups & FormulaTokenGroups.Limit) != 0)
            {
                place = place switch
                {
                    FormulaScript.LowerLimit => FormulaScript.RightSub,
                    FormulaScript.UpperLimit => FormulaScript.RightSup,
                    _ => place,
                };
            }

            bool isLimit = place is FormulaScript.LowerLimit or FormulaScript.UpperLimit;
            if (Font.Height > format.BaseHeight / 3)
                script.SetSize(Fraction(format, isLimit ? FormulaRelativeSize.Limits : FormulaRelativeSize.Index));

            script.Arrange(device, format);

            long distance = format.IsTextMode ? 0 : height * format.Distance(place switch
            {
                FormulaScript.RightSub or FormulaScript.LeftSub => FormulaDistance.Subscript,
                FormulaScript.RightSup or FormulaScript.LeftSup => FormulaDistance.Superscript,
                FormulaScript.LowerLimit => FormulaDistance.LowerLimit,
                _ => FormulaDistance.UpperLimit,
            }) / 100;

            FormulaPoint at;
            switch (place)
            {
                case FormulaScript.RightSub or FormulaScript.LeftSub:
                    at = script.Rect.AlignTo(
                        beside,
                        place == FormulaScript.LeftSub ? RectSide.Left : RectSide.Right,
                        RectHorizontal.Center,
                        RectVertical.Bottom);
                    at = at with { Y = Math.Max(at.Y + distance, limit) };
                    break;

                case FormulaScript.RightSup or FormulaScript.LeftSup:
                    at = script.Rect.AlignTo(
                        beside,
                        place == FormulaScript.LeftSup ? RectSide.Left : RectSide.Right,
                        RectHorizontal.Center,
                        RectVertical.Top);
                    at = at with { Y = Math.Min(at.Y - distance, limit - script.Rect.Height) };
                    break;

                case FormulaScript.LowerLimit:
                    at = script.Rect.AlignTo(body.Rect, RectSide.Bottom, RectHorizontal.Center, RectVertical.Baseline);
                    at = at with { Y = at.Y + distance };
                    break;

                default:
                    at = script.Rect.AlignTo(body.Rect, RectSide.Top, RectHorizontal.Center, RectVertical.Baseline);
                    at = at with { Y = at.Y - distance };
                    break;
            }

            script.MoveTo(at);
            Rect.ExtendKeepingLines(script.Rect, RectBaseline.This);
            if (isLimit) beside = Rect;
        }
    }
}

/// <summary>A root: index, sign, radicand. <c>SmRootNode</c>.</summary>
internal sealed class FormulaRootNode(FormulaToken token) : FormulaNode(token)
{
    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        FormulaNode? index = Children[0];
        FormulaNode sign = Children[1]!;
        FormulaNode body = Children[2]!;

        body.Arrange(device, format);
        long offset = (body.Rect.Bottom - body.Rect.AlignB) / 2;
        long height = body.Rect.Height - offset + Percent(format, FormulaDistance.Root);

        sign.AdaptToY(device, Math.Max(0, height));
        sign.AdaptToX(device, body.Rect.ItalicWidth);
        sign.Arrange(device, format);
        sign.Rect = sign.Rect.AsGlyphRect();

        FormulaPoint at = sign.Rect.AlignTo(body.Rect, RectSide.Left, RectHorizontal.Center, RectVertical.Baseline);
        sign.MoveTo(at with { Y = sign.Rect.Top + body.Rect.Bottom - sign.Rect.Bottom - offset });

        if (index is not null)
        {
            index.SetSize(Fraction(format, FormulaRelativeSize.Index));
            index.Arrange(device, format);
            long x = sign.Rect.Left + (sign.Rect.Width * 70 / 100) - (index.Rect.Width + index.Rect.ItalicRightSpace);
            long y = sign.Rect.Top + (sign.Rect.Height * 52 / 100) - index.Rect.Height;
            index.MoveTo(new FormulaPoint(Math.Min(x, sign.Rect.Left + (sign.Rect.Width * 30 / 100)), y));
        }

        Rect = body.Rect;
        Rect.ExtendBy(sign.Rect, RectBaseline.This);
        if (index is not null) Rect.ExtendKeepingLines(index.Rect, RectBaseline.This);
    }
}

/// <summary>Brackets round a body: left, body, right. <c>SmBraceNode</c>.</summary>
internal sealed class FormulaBraceNode(FormulaToken token) : FormulaNode(token)
{
    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        FormulaNode left = Children[0]!;
        FormulaNode body = Children[1]!;
        FormulaNode right = Children[2]!;

        body.Arrange(device, format);

        bool scales = body.Rect.Height > 0 && (Scale == FormulaScale.Height || format.ScalesNormalBrackets);
        bool isAbsolute = Token.Type == FormulaTokenType.Abs;

        if (scales)
        {
            long height = (body as FormulaBraceBodyNode)?.BodyHeight ?? body.Rect.Height;
            if (!isAbsolute)
            {
                height += 2 * (height * format.Distance(Scale == FormulaScale.Height
                    ? FormulaDistance.BracketSize
                    : FormulaDistance.NormalBracketSize) / 100);
            }

            // A tall bracket is not a wide one: the width stops growing at one and a half times the base size.
            long width = Math.Min(height * 60 / 100, format.BaseHeight * 3L / 2) * 182 / 267;
            foreach (FormulaNode bracket in (ReadOnlySpan<FormulaNode>)[left, right])
            {
                if (bracket.Token.Symbol is not ("\u2223" or "\u2225" or "|" or "\u2016"))
                    bracket.Font = bracket.Font.Sized(width, left.Font.Height);
            }

            left.AdaptToY(device, height);
            right.AdaptToY(device, height);
        }

        left.Arrange(device, format);
        right.Arrange(device, format);

        long distance = isAbsolute ? 0 : Percent(format, FormulaDistance.BracketSpace);
        RectVertical vertical = scales ? RectVertical.CenterY : RectVertical.Baseline;

        FormulaPoint at = left.Rect.AlignTo(body.Rect, RectSide.Left, RectHorizontal.Center, vertical);
        left.MoveTo(at with { X = at.X - distance });
        at = right.Rect.AlignTo(body.Rect, RectSide.Right, RectHorizontal.Center, vertical);
        right.MoveTo(at with { X = at.X + distance });

        Rect = body.Rect;
        Rect.ExtendBy(left.Rect, RectBaseline.This);
        Rect.ExtendBy(right.Rect, RectBaseline.This);
    }
}

/// <summary>What stands between brackets: parts, with separators at the odd places. <c>SmBracebodyNode</c>.</summary>
internal sealed class FormulaBraceBodyNode(FormulaToken token) : FormulaNode(token)
{
    /// <summary>The height of the parts without their separators.</summary>
    public long BodyHeight { get; private set; }

    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        if (Children.Length == 0) return;

        for (int i = 0; i < Children.Length; i += 2) Children[i]!.Arrange(device, format);

        FormulaRect reference = Children[0]!.Rect;
        for (int i = 0; i < Children.Length; i += 2)
        {
            FormulaRect part = Children[i]!.Rect;
            part.MoveTo(part.AlignTo(reference, RectSide.Right, RectHorizontal.Center, RectVertical.Baseline));
            reference.ExtendBy(part, RectBaseline.Xor);
        }

        BodyHeight = reference.Height;
        bool scales = Scale == FormulaScale.Height || format.ScalesNormalBrackets;
        long height = scales ? reference.Height : Font.Height;
        if (scales)
        {
            height += 2 * (height * format.Distance(Scale == FormulaScale.Height
                ? FormulaDistance.BracketSize
                : FormulaDistance.NormalBracketSize) / 100);
        }

        for (int i = 1; i < Children.Length; i += 2)
        {
            Children[i]!.AdaptToY(device, height);
            Children[i]!.Arrange(device, format);
        }

        long distance = Percent(format, FormulaDistance.BracketSpace);
        FormulaNode left = Children[0]!;
        Rect = left.Rect;
        for (int i = 1; i < Children.Length; i++)
        {
            bool isSeparator = i % 2 != 0;
            RectVertical vertical = isSeparator ? RectVertical.CenterY : RectVertical.Baseline;
            FormulaNode right = Children[i]!;
            FormulaPoint x = right.Rect.AlignTo(left.Rect, RectSide.Right, RectHorizontal.Center, vertical);
            FormulaPoint y = right.Rect.AlignTo(reference, RectSide.Right, RectHorizontal.Center, vertical);
            right.MoveTo(new FormulaPoint(x.X + distance, y.Y));
            Rect.ExtendBy(right.Rect, isSeparator ? RectBaseline.This : RectBaseline.Xor);
            left = right;
        }
    }
}

/// <summary>A brace over or under a body: body, brace, script. <c>SmVerticalBraceNode</c>.</summary>
internal sealed class FormulaVerticalBraceNode(FormulaToken token) : FormulaNode(token)
{
    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        FormulaNode body = Children[0]!;
        FormulaNode brace = Children[1]!;
        FormulaNode script = Children[2]!;

        body.Arrange(device, format);
        script.SetSize(Fraction(format, FormulaRelativeSize.Limits));
        brace.SetSize(1.5);
        if (body.Rect.ItalicWidth > 0) brace.AdaptToX(device, body.Rect.ItalicWidth);
        brace.Arrange(device, format);
        script.Arrange(device, format);

        bool isOver = Token.Type == FormulaTokenType.Overbrace;
        RectSide side = isOver ? RectSide.Top : RectSide.Bottom;
        long height = body.Font.Height;
        long toBody = height * format.Distance(FormulaDistance.OrnamentSize) / 100;
        long toScript = height * format.Distance(isOver ? FormulaDistance.UpperLimit : FormulaDistance.LowerLimit) / 100;

        FormulaPoint at = brace.Rect.AlignTo(body.Rect, side, RectHorizontal.Center, RectVertical.Baseline);
        brace.MoveTo(at with { Y = at.Y + (isOver ? -toBody : toBody) });
        at = script.Rect.AlignTo(brace.Rect, side, RectHorizontal.Center, RectVertical.Baseline);
        script.MoveTo(at with { Y = at.Y + (isOver ? -toScript : toScript) });

        Rect = body.Rect;
        Rect.ExtendBy(brace.Rect, RectBaseline.This);
        Rect.ExtendBy(script.Rect, RectBaseline.This);
    }
}

/// <summary>A large operator and what it applies to. <c>SmOperNode</c>.</summary>
internal sealed class FormulaOperatorNode(FormulaToken token) : FormulaNode(token)
{
    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        FormulaNode sign = Children[0]!;
        FormulaNode body = Children[1]!;
        FormulaNode symbol = sign is FormulaScriptNode ? sign.Children[0]! : sign;

        symbol.SetSize((double)SymbolHeight(symbol, format) / symbol.Font.Height);
        body.Arrange(device, format);

        bool grows = symbol.Token.Type == FormulaTokenType.Intd && symbol.Font.Height < body.Rect.Height;
        if (grows) symbol.SetSize((double)body.Rect.Height / symbol.Font.Height);

        sign.Arrange(device, format);

        FormulaPoint at = sign.Rect.AlignTo(
            body.Rect, RectSide.Left, RectHorizontal.Center, grows ? RectVertical.CenterY : RectVertical.Mid);
        sign.MoveTo(at with { X = at.X - Percent(format, FormulaDistance.OperatorSpace) });

        Rect = body.Rect;
        Rect.ExtendBy(sign.Rect, RectBaseline.This);
    }

    private long SymbolHeight(FormulaNode symbol, FormulaFormat format)
    {
        long height = Font.Height;
        if (Token.Type is FormulaTokenType.Lim or FormulaTokenType.Liminf or FormulaTokenType.Limsup) return height;

        if (!format.IsTextMode)
        {
            height += height * 20 / 100;
            height += height * format.Distance(FormulaDistance.OperatorSize) / 100;
            height = height * 686 / 845;
        }

        return symbol.Token.Type == FormulaTokenType.Special ? height * 845 / 686 : height;
    }
}

/// <summary><c>alignl</c>, <c>alignc</c> or <c>alignr</c>. <c>SmAlignNode</c>.</summary>
internal sealed class FormulaAlignNode(FormulaToken token) : FormulaNode(token)
{
    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        SetHorizontal(Token.Type switch
        {
            FormulaTokenType.Alignl => RectHorizontal.Left,
            FormulaTokenType.Alignr => RectHorizontal.Right,
            _ => RectHorizontal.Center,
        });
        Children[0]!.Arrange(device, format);
        Rect = Children[0]!.Rect;
    }
}

/// <summary>An ornament and its body. <c>SmAttributeNode</c>.</summary>
internal sealed class FormulaAttributeNode(FormulaToken token) : FormulaNode(token)
{
    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        FormulaNode ornament = Children[0]!;
        FormulaNode body = Children[1]!;

        body.Arrange(device, format);
        if (Scale == FormulaScale.Width) ornament.AdaptToX(device, body.Rect.ItalicWidth);
        ornament.Arrange(device, format);

        long distance = 0;
        RectVertical vertical;
        switch (Token.Type)
        {
            case FormulaTokenType.Underline:
                vertical = RectVertical.AttributeLo;
                break;
            case FormulaTokenType.Overstrike:
                vertical = RectVertical.AttributeMid;
                break;
            default:
                vertical = RectVertical.AttributeHi;
                if (body is FormulaAttributeNode) distance = Percent(format, FormulaDistance.OrnamentSpace);
                break;
        }

        FormulaPoint at = ornament.Rect.AlignTo(body.Rect, RectSide.Attribute, RectHorizontal.Center, vertical);
        ornament.MoveTo(at with { Y = at.Y - distance });

        Rect = body.Rect;
        Rect.ExtendKeepingLines(ornament.Rect, RectBaseline.This);
    }
}

/// <summary>A font attribute over a body, which is child 1. <c>SmFontNode</c>.</summary>
internal sealed class FormulaFontNode(FormulaToken token) : FormulaNode(token)
{
    public double Size { get; set; } = 1;
    public FormulaSizeChange Change { get; set; } = FormulaSizeChange.Multiply;

    public override void Prepare(FormulaFormat format)
    {
        base.Prepare(format);

        FormulaFontRole? role = Token.Type switch
        {
            FormulaTokenType.Fixed => FormulaFontRole.Fixed,
            FormulaTokenType.Sans => FormulaFontRole.Sans,
            FormulaTokenType.Serif => FormulaFontRole.Serif,
            _ => null,
        };
        if (role is { } chosen) SetFont(FontOf(format, chosen));
        Locks |= FormulaFontLock.Face;
    }

    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        FormulaNode body = Children[1]!;
        switch (Token.Type)
        {
            case FormulaTokenType.Size:
                body.SetFontSize(Size, Change);
                break;
            case FormulaTokenType.Sans or FormulaTokenType.Serif or FormulaTokenType.Fixed:
                body.SetFont(Font);
                break;
            case FormulaTokenType.Phantom:
                SetPhantom(true);
                break;
            case FormulaTokenType.Bold:
                SetAttribute(FormulaFontAttributes.Bold, true);
                break;
            case FormulaTokenType.Italic:
                SetAttribute(FormulaFontAttributes.Italic, true);
                break;
            case FormulaTokenType.Nbold:
                SetAttribute(FormulaFontAttributes.Bold, false);
                break;
            case FormulaTokenType.Nitalic:
                SetAttribute(FormulaFontAttributes.Italic, false);
                break;
            default:
                if ((Token.Groups & FormulaTokenGroups.Color) != 0) SetColour(Token.Colour);
                break;
        }

        body.Arrange(device, format);
        Rect = body.Rect;
    }
}

/// <summary>Rows and columns. <c>SmMatrixNode</c>.</summary>
internal sealed class FormulaMatrixNode(FormulaToken token, int rows, int columns) : FormulaNode(token)
{
    public override FormulaNode LeftMost => this;

    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        long[] widths = new long[columns];
        for (int i = Children.Length - 1; i >= 0; i--)
        {
            if (Children[i] is not { } cell) continue;
            cell.Arrange(device, format);
            widths[i % columns] = Math.Max(widths[i % columns], cell.Rect.ItalicWidth);
        }

        long unit = 3 * Font.Height;
        long across = unit * format.Distance(FormulaDistance.MatrixColumn) / 100;
        long down = unit * format.Distance(FormulaDistance.MatrixRow) / 100;

        long[] lefts = new long[columns];
        long x = 0;
        for (int column = 0; column < columns; column++)
        {
            lefts[column] = x;
            x += widths[column] + across;
        }

        Rect = default;
        for (int row = 0; row < rows; row++)
        {
            FormulaRect line = default;
            for (int column = 0; column < columns; column++)
            {
                FormulaNode cell = Children[(row * columns) + column]!;
                FormulaPoint at = cell.Rect.AlignTo(line, RectSide.Right, RectHorizontal.Center, RectVertical.Baseline);
                long left = cell.LeftMost.Horizontal switch
                {
                    RectHorizontal.Left => lefts[column],
                    RectHorizontal.Center =>
                        cell.Rect.Left + lefts[column] + (widths[column] / 2) - cell.Rect.ItalicCenterX,
                    _ => lefts[column] + widths[column] - cell.Rect.ItalicWidth,
                };
                cell.MoveTo(at with { X = left });
                line.ExtendBy(cell.Rect, RectBaseline.Xor);
            }

            FormulaPoint place = line.AlignTo(Rect, RectSide.Bottom, RectHorizontal.Center, RectVertical.Baseline);
            FormulaPoint delta = new(0, place.Y + (row > 0 ? down : 0) - line.Top);
            line.Move(delta);
            for (int column = 0; column < columns; column++) Children[(row * columns) + column]!.Move(delta);
            Rect.ExtendBy(line, RectBaseline.None);
        }
    }
}

/// <summary>The line of a slanted fraction. <c>SmPolyLineNode</c>.</summary>
internal sealed class FormulaDiagonalLineNode(FormulaToken token) : FormulaNode(token)
{
    private long _width;
    private long _height;

    /// <summary>The line's thickness with its margins.</summary>
    public long Thickness { get; private set; }

    public override void AdaptToX(FormulaDevice device, long width) => _width = width;

    public override void AdaptToY(FormulaDevice device, long height)
    {
        Font = Font.WithFrozenBorder();
        _height = height;
    }

    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        Thickness = Percent(format, FormulaDistance.StrokeWidth) + (2 * Font.BorderWidth);
        Rect = FormulaRect.Box(_width, _height);
    }
}

/// <summary>A filled bar. <c>SmRectangleNode</c>.</summary>
internal sealed class FormulaBarNode(FormulaToken token) : FormulaNode(token)
{
    private long _width;
    private long _height;

    public override void AdaptToX(FormulaDevice device, long width) => _width = width;

    public override void AdaptToY(FormulaDevice device, long height)
    {
        Font = Font.WithFrozenBorder();
        _height = height;
    }

    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        long height = _height == 0 ? Font.Height / 30 : _height;
        long width = _width == 0 ? Font.Height / 3 : _width;
        Rect = FormulaRect.Box(width, height + (2 * Font.BorderWidth));
    }
}

/// <summary>Letters, digits or quoted text. <c>SmTextNode</c>.</summary>
internal class FormulaTextNode(FormulaToken token, FormulaFontRole role) : FormulaNode(token)
{
    public string Text { get; protected set; } = token.Text;

    public override void Prepare(FormulaFormat format)
    {
        base.Prepare(format);
        if (Token.Type == FormulaTokenType.Text) SetHorizontal(RectHorizontal.Left);

        Text = Token.Text;
        Font = FontOf(format, role);
        if (Font.IsItalic) Attributes |= FormulaFontAttributes.Italic;
        if (Font.IsBold) Attributes |= FormulaFontAttributes.Bold;
        if (Text == ":" || HasArabic(Text)) Attributes &= ~FormulaFontAttributes.Italic;
    }

    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        ApplyAttributes();
        Font = Font.Scaled(Fraction(
            format, role == FormulaFontRole.Function ? FormulaRelativeSize.Function : FormulaRelativeSize.Text));
        Rect = BoxOf(device, format, Text, Font);
    }

    protected static bool HasArabic(string text)
    {
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (rune.Value is (>= 0x0600 and <= 0x06FF and not 0x060C and not 0x061B and not 0x061F)
                or (>= 0x0750 and <= 0x077F) or (>= 0x08A0 and <= 0x08FF)
                or (>= 0xFB50 and <= 0xFDFF) or (>= 0xFE70 and <= 0xFEFF) or (>= 0x1EE00 and <= 0x1EEFF))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>A <c>%name</c> symbol. <c>SmSpecialNode</c>, and <c>SmGlyphSpecialNode</c> as an operator.</summary>
internal sealed class FormulaSymbolNode(FormulaToken token, bool isOperator) : FormulaTextNode(token, FormulaFontRole.Variable)
{
    public override void Prepare(FormulaFormat format)
    {
        base.Prepare(format);

        bool isKnown = FormulaTables.TrySymbol(Token.Text.Length > 0 ? Token.Text[1..] : string.Empty, out FormulaSymbol symbol);
        Text = isKnown ? symbol.Text : Token.Text;
        Locks |= FormulaFontLock.Face;

        if (isKnown && symbol.IsItalicVariant)
        {
            Attributes |= FormulaFontAttributes.Italic;
            return;
        }

        if (!isKnown && !HasArabic(Text)) return;

        bool isItalic = symbol.Set == 'G'
            && (format.GreekStyle == 1 || (format.GreekStyle == 2 && !(Text[0] is >= '\u0391' and <= '\u03A9')));
        Attributes = isItalic ? Attributes | FormulaFontAttributes.Italic : Attributes & ~FormulaFontAttributes.Italic;
    }

    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        ApplyAttributes();
        Rect = BoxOf(device, format, Text, Font);
        if (isOperator) Rect = Rect.AsGlyphRect();
    }
}

/// <summary>A sign of the math font. <c>SmMathSymbolNode</c>.</summary>
internal class FormulaSignNode : FormulaTextNode
{
    public FormulaSignNode(FormulaToken token)
        : base(token, FormulaFontRole.Math) => Text = token.Symbol;

    public override void Prepare(FormulaFormat format)
    {
        string text = Text;
        base.Prepare(format);
        Text = text;
        Locks |= FormulaFontLock.Face | FormulaFontLock.Italic;
    }

    /// <summary>Widens the sign to a width.</summary>
    public override void AdaptToX(FormulaDevice device, long width)
    {
        Font = Font.Sized(width, Font.Height);
        long measured = BoxOf(device, null, Text, Font).ItalicWidth;
        Font = Font.Sized(Font.Width * width / (measured != 0 ? measured : 1), Font.Height);
    }

    /// <summary>Raises the sign to a height, keeping its width.</summary>
    public override void AdaptToY(FormulaDevice device, long height)
    {
        Font = Font.WithFrozenBorder();
        long width = Font.Width != 0 ? Font.Width : FormulaDevice.NaturalWidth(Font);
        Font = Font.Sized(width, height);
        long measured = Text.Length > 0 ? BoxOf(device, null, Text, Font).Height : 0;
        Font = Font.Sized(width, height * height / (measured != 0 ? measured : 1));
    }

    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        if (Text.Length == 0)
        {
            Rect = default;
            return;
        }

        base.Arrange(device, format);
    }
}

/// <summary>The sign of a root, with the bar over the radicand. <c>SmRootSymbolNode</c>.</summary>
internal sealed class FormulaRootSignNode(FormulaToken token) : FormulaSignNode(token)
{
    /// <summary>How wide the radicand is.</summary>
    public long BodyWidth { get; private set; }

    public override void AdaptToX(FormulaDevice device, long width) => BodyWidth = width;

    public override void AdaptToY(FormulaDevice device, long height) => base.AdaptToY(device, height + (height / 10));
}

/// <summary>The grey box of a missing part. <c>SmPlaceNode</c>.</summary>
internal sealed class FormulaPlaceNode(FormulaToken token) : FormulaSignNode(token)
{
    public override void Prepare(FormulaFormat format)
    {
        base.Prepare(format);
        Font = Font with { Colour = 0x808080 };
        Locks |= FormulaFontLock.Colour;
    }
}

/// <summary>The red mark of something that could not be read. <c>SmErrorNode</c>.</summary>
internal sealed class FormulaErrorNode : FormulaSignNode
{
    public FormulaErrorNode(FormulaToken token)
        : base(token) => Text = "\u00BF";

    public override void Prepare(FormulaFormat format)
    {
        base.Prepare(format);
        Font = Font with { Colour = 0xFF0000 };
        Locks |= FormulaFontLock.Phantom | FormulaFontLock.Bold | FormulaFontLock.Italic
                 | FormulaFontLock.Colour | FormulaFontLock.Face | FormulaFontLock.Size;
    }
}

/// <summary>Empty room. <c>SmBlankNode</c>.</summary>
internal sealed class FormulaBlankNode(FormulaToken token) : FormulaNode(token)
{
    /// <summary>How many tenths of the font height wide it is.</summary>
    public int Count { get; set; }

    public override void Prepare(FormulaFormat format)
    {
        base.Prepare(format);
        Font = FontOf(format, FormulaFontRole.Variable);
        Locks |= FormulaFontLock.Face | FormulaFontLock.Bold | FormulaFontLock.Italic;
    }

    public override void Arrange(FormulaDevice device, FormulaFormat format)
    {
        Rect = BoxOf(device, format, " ", Font);
        Rect.SetItalicSpaces(0, 0);
        Rect.Width = Count * (Font.Height / 10);
    }
}
