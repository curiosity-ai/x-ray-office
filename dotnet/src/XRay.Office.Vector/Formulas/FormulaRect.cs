namespace XRay.Office.Vector.Formulas;

/// <summary>Where <see cref="FormulaRect.AlignTo"/> puts a box beside another: <c>RectPos</c>.</summary>
internal enum RectSide { Left, Right, Top, Bottom, Attribute }

/// <summary><c>RectHorAlign</c>.</summary>
internal enum RectHorizontal { Left, Center, Right }

/// <summary><c>RectVerAlign</c>.</summary>
internal enum RectVertical { Top, Mid, Bottom, Baseline, CenterY, AttributeHi, AttributeMid, AttributeLo }

/// <summary>Whose baseline a union keeps: <c>RectCopyMBL</c>.</summary>
internal enum RectBaseline { This, Arg, None, Xor }

/// <summary>A point in twips.</summary>
internal readonly record struct FormulaPoint(long X, long Y);

/// <summary>
/// A formula box with its alignment lines: <c>SmRect</c> (<c>starmath/source/rect.cxx</c>).
/// </summary>
/// <remarks>
/// Whole twips throughout, and inclusive the way <c>tools::Rectangle</c> is: <see cref="Right"/> is the
/// last column inside the box. Every division truncates, as the original's does; rounding instead moves
/// parts of a formula by a twip and its size with them.
/// </remarks>
internal struct FormulaRect
{
    private long _baseline;
    private bool _hasAlignInfo;

    public long Left { get; private set; }
    public long Top { get; private set; }
    public long Width { get; set; }
    public long Height { get; private set; }

    public readonly long Right => Left + Width - 1;
    public readonly long Bottom => Top + Height - 1;
    public readonly long CenterY => (Top + Bottom) / 2;
    public readonly FormulaPoint TopLeft => new(Left, Top);

    public long AlignT { get; private set; }
    public long AlignM { get; private set; }
    public long AlignB { get; private set; }
    public long GlyphTop { get; private set; }
    public long GlyphBottom { get; private set; }
    public long HiAttrFence { get; private set; }
    public long LoAttrFence { get; private set; }
    public long ItalicLeftSpace { get; private set; }
    public long ItalicRightSpace { get; private set; }
    public long BorderWidth { get; private set; }
    public bool HasBaseline { get; private set; }

    public readonly long Baseline => _baseline;
    public readonly long BaselineOffset => _baseline - Top;
    public readonly long ItalicLeft => Left - ItalicLeftSpace;
    public readonly long ItalicRight => Right + ItalicRightSpace;
    public readonly long ItalicCenterX => (ItalicLeft + ItalicRight) / 2;
    public readonly long ItalicWidth => Width + ItalicLeftSpace + ItalicRightSpace;
    public readonly bool IsEmpty => Width == 0 || Height == 0;

    /// <summary><c>SmFromTo</c>: a point part of the way from one coordinate to another.</summary>
    public static long Between(long from, long to, double fraction) => from + (long)(fraction * (to - from));

    /// <summary>A box without a baseline: <c>SmRect(nWidth, nHeight)</c>.</summary>
    public static FormulaRect Box(long width, long height)
    {
        FormulaRect rect = new() { Width = width, Height = height, _hasAlignInfo = true };
        rect.AlignT = rect.GlyphTop = rect.HiAttrFence = rect.Top;
        rect.AlignB = rect.GlyphBottom = rect.LoAttrFence = rect.Bottom;
        rect.AlignM = (rect.AlignT + rect.AlignB) / 2;
        return rect;
    }

    /// <summary>The box of a text: <c>SmRect(rDev, pFormat, rText, nBorder)</c>.</summary>
    /// <param name="metrics">What the font says about the text.</param>
    /// <param name="fontHeight">The font's height.</param>
    /// <param name="mayShrink">
    /// True for a symbol of the math font, whose box is its ink rather than the font's line.
    /// </param>
    /// <param name="ornamentDistance"><c>DIS_ORNAMENTSIZE</c>, or 0 without a format.</param>
    /// <param name="border">The border width.</param>
    public static FormulaRect Text(
        in FormulaTextMetrics metrics, long fontHeight, bool mayShrink, long ornamentDistance, long border)
    {
        FormulaRect rect = new()
        {
            Width = metrics.Width,
            Height = metrics.Height,
            BorderWidth = border,
            HasBaseline = true,
            _hasAlignInfo = true,
            _baseline = metrics.Ascent,
        };
        rect.AlignT = rect._baseline - (fontHeight * 750 / 1000);
        rect.AlignM = rect._baseline - (fontHeight * 121 / 422);
        rect.AlignB = rect._baseline;

        rect.ItalicLeftSpace = rect.Left - metrics.InkLeft + border;
        rect.ItalicRightSpace = metrics.InkRight - rect.Right + border;
        if (rect.ItalicLeftSpace < 0 && !mayShrink) rect.ItalicLeftSpace = 0;
        if (rect.ItalicRightSpace < 0 && !mayShrink) rect.ItalicRightSpace = 0;

        rect.HiAttrFence = metrics.InkTop - 1 - border - (fontHeight * ornamentDistance / 100);
        rect.LoAttrFence = Between(rect.AlignB, rect.Bottom, 0.0);
        rect.GlyphTop = metrics.InkTop - border;
        rect.GlyphBottom = metrics.InkBottom + border;

        if (mayShrink)
        {
            rect.SetTop(rect.GlyphTop);
            rect.SetBottom(rect.GlyphBottom);
        }

        if (rect.HiAttrFence < rect.Top) rect.HiAttrFence = rect.Top;
        if (rect.LoAttrFence > rect.Bottom) rect.LoAttrFence = rect.Bottom;
        return rect;
    }

    public void SetLeft(long left)
    {
        if (left > Right) return;
        Width = Right - left + 1;
        Left = left;
    }

    public void SetRight(long right)
    {
        if (right >= Left) Width = right - Left + 1;
    }

    public void SetTop(long top)
    {
        if (top > Bottom) return;
        Height = Bottom - top + 1;
        Top = top;
    }

    public void SetBottom(long bottom)
    {
        if (bottom >= Top) Height = bottom - Top + 1;
    }

    public void SetItalicSpaces(long left, long right)
    {
        ItalicLeftSpace = left;
        ItalicRightSpace = right;
    }

    public void Move(FormulaPoint by)
    {
        Left += by.X;
        Top += by.Y;
        _baseline += by.Y;
        AlignT += by.Y;
        AlignM += by.Y;
        AlignB += by.Y;
        GlyphTop += by.Y;
        GlyphBottom += by.Y;
        HiAttrFence += by.Y;
        LoAttrFence += by.Y;
    }

    public void MoveTo(FormulaPoint to) => Move(new FormulaPoint(to.X - Left, to.Y - Top));

    /// <summary>The box cut to its ink: <c>AsGlyphRect</c>.</summary>
    public readonly FormulaRect AsGlyphRect()
    {
        FormulaRect rect = this;
        rect.SetTop(GlyphTop);
        rect.SetBottom(GlyphBottom);
        return rect;
    }

    /// <summary>Where this box's corner goes to stand beside another.</summary>
    public readonly FormulaPoint AlignTo(
        in FormulaRect other, RectSide side, RectHorizontal horizontal, RectVertical vertical)
    {
        long x = Left;
        long y = Top;

        switch (side)
        {
            case RectSide.Left:
                x = other.ItalicLeft - ItalicRightSpace - Width;
                break;
            case RectSide.Right:
                x = other.ItalicRight + 1 + ItalicLeftSpace;
                break;
            case RectSide.Top:
                y = other.Top - Height;
                break;
            case RectSide.Bottom:
                y = other.Bottom + 1;
                break;
            default:
                x = other.ItalicCenterX - (ItalicWidth / 2) + ItalicLeftSpace;
                break;
        }

        if (side is RectSide.Top or RectSide.Bottom)
        {
            x += horizontal switch
            {
                RectHorizontal.Left => other.ItalicLeft - ItalicLeft,
                RectHorizontal.Center => other.ItalicCenterX - ItalicCenterX,
                _ => other.ItalicRight - ItalicRight,
            };
            return new FormulaPoint(x, y);
        }

        y += vertical switch
        {
            RectVertical.Top => other.AlignT - AlignT,
            RectVertical.Mid => other.AlignM - AlignM,
            RectVertical.Baseline => HasBaseline && other.HasBaseline
                ? other._baseline - _baseline
                : other.AlignM - AlignM,
            RectVertical.Bottom => other.AlignB - AlignB,
            RectVertical.CenterY => other.CenterY - CenterY,
            RectVertical.AttributeHi => other.HiAttrFence - Bottom,
            RectVertical.AttributeMid => Between(other.AlignB, other.AlignT, 0.4) - CenterY,
            _ => other.LoAttrFence - Top,
        };
        return new FormulaPoint(x, y);
    }

    /// <summary>Grows this box over another.</summary>
    public void ExtendBy(in FormulaRect other, RectBaseline mode)
    {
        long left = Math.Min(ItalicLeft, other.ItalicLeft);
        long right = Math.Max(ItalicRight, other.ItalicRight);

        Union(other);
        SetItalicSpaces(Left - left, right - Right);

        if (!_hasAlignInfo)
        {
            _baseline = other._baseline;
            HasBaseline = other.HasBaseline;
            AlignT = other.AlignT;
            AlignM = other.AlignM;
            AlignB = other.AlignB;
            _hasAlignInfo = other._hasAlignInfo;
            LoAttrFence = other.LoAttrFence;
            HiAttrFence = other.HiAttrFence;
            return;
        }

        if (!other._hasAlignInfo) return;

        AlignT = Math.Min(AlignT, other.AlignT);
        AlignB = Math.Max(AlignB, other.AlignB);
        HiAttrFence = Math.Min(HiAttrFence, other.HiAttrFence);
        LoAttrFence = Math.Max(LoAttrFence, other.LoAttrFence);

        if (mode == RectBaseline.None)
        {
            HasBaseline = false;
            AlignM = (AlignT + AlignB) / 2;
        }
        else if (mode == RectBaseline.Arg || (mode == RectBaseline.Xor && !HasBaseline))
        {
            _baseline = other._baseline;
            HasBaseline = other.HasBaseline;
            AlignM = other.AlignM;
        }
    }

    /// <summary>Grows this box and sets its middle line.</summary>
    public void ExtendBy(in FormulaRect other, RectBaseline mode, long alignM)
    {
        ExtendBy(other, mode);
        AlignM = alignM;
    }

    /// <summary>Grows this box but keeps its own vertical alignment lines.</summary>
    public void ExtendKeepingLines(in FormulaRect other, RectBaseline mode)
    {
        (long t, long m, long b, long baseline, bool info) = (AlignT, AlignM, AlignB, _baseline, _hasAlignInfo);
        ExtendBy(other, mode);
        (AlignT, AlignM, AlignB, _baseline, _hasAlignInfo) = (t, m, b, baseline, info);
    }

    private void Union(in FormulaRect other)
    {
        if (other.IsEmpty) return;

        long left = other.Left;
        long right = other.Right;
        long top = other.Top;
        long bottom = other.Bottom;
        long glyphTop = other.GlyphTop;
        long glyphBottom = other.GlyphBottom;

        if (!IsEmpty)
        {
            left = Math.Min(left, Left);
            right = Math.Max(right, Right);
            top = Math.Min(top, Top);
            bottom = Math.Max(bottom, Bottom);
            glyphTop = Math.Min(glyphTop, GlyphTop);
            glyphBottom = Math.Max(glyphBottom, GlyphBottom);
        }

        SetLeft(left);
        SetRight(right);
        SetTop(top);
        SetBottom(bottom);
        GlyphTop = glyphTop;
        GlyphBottom = glyphBottom;
    }
}
