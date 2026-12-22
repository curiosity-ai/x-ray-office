using System.Text;

using XRay.Office.Core.Geometry;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Threading;
using XRay.Office.Core.Units;
using XRay.Office.Text.Fonts;

namespace XRay.Office.Vector.Formulas;

/// <summary>A formula that has been laid out.</summary>
/// <param name="Image">The drawing, whose own size is the formula's.</param>
/// <param name="Ascent">How far the formula's baseline is under its top.</param>
/// <param name="Text">The characters drawn, in the order they are drawn.</param>
public sealed record FormulaPicture(VectorImage Image, Length Ascent, string Text);

/// <summary>
/// Lays out and draws a formula written in LibreOffice Math's own language.
/// </summary>
/// <remarks>
/// <para>
/// LibreOffice reads every other notation into this language first — an OOXML equation, MathML — so it is the
/// form the formats share here too, and the layout below it is Math's (<c>starmath</c>).
/// </para>
/// <para>
/// The result is a picture because that is what a formula is to the documents that hold one: an object of a
/// fixed size, which a line of text sets on its baseline and never breaks.
/// </para>
/// </remarks>
public static class FormulaRenderer
{
    /// <summary>The longest text accepted. The longest of the formulas met so far has under two thousand.</summary>
    public const int MaximumLength = 100_000;

    private static readonly Lazy<SystemFontResolver> SharedFonts = new(() => SystemFontResolver.Build());

    /// <summary>Lays a formula out.</summary>
    /// <param name="text">The formula.</param>
    /// <param name="format">How to set it; null for <see cref="FormulaFormat.Default"/>.</param>
    /// <param name="fonts">Where its fonts come from; null for the installed ones.</param>
    /// <returns>Null for a formula that is too long or nested too deeply to be laid out.</returns>
    public static FormulaPicture? Draw(string text, FormulaFormat? format = null, SystemFontResolver? fonts = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        OfficeOperation.ThrowIfCancelled();

        if (text.Length > MaximumLength) return null;
        if (FormulaParser.Parse(text) is not { } tree || IsTooDeep(tree)) return null;

        FormulaFormat chosen = format ?? FormulaFormat.Default;
        FormulaDevice device = new(fonts ?? SharedFonts.Value);
        tree.Prepare(chosen);
        tree.Arrange(device, chosen);

        long leftSpace = chosen.BaseHeight * (long)chosen.Distance(FormulaDistance.LeftSpace) / 100;
        long topSpace = chosen.BaseHeight * (long)chosen.Distance(FormulaDistance.TopSpace) / 100;
        long width = tree.Rect.Width + leftSpace
            + (chosen.BaseHeight * (long)chosen.Distance(FormulaDistance.RightSpace) / 100);
        long height = tree.Rect.Height + topSpace
            + (chosen.BaseHeight * (long)chosen.Distance(FormulaDistance.BottomSpace) / 100);

        // `SmDocShell::GetVisArea`: a formula with nothing in it still takes room.
        if (width <= 1) width = 2000;
        if (height <= 0) height = 1000;

        DisplayList content = new();
        StringBuilder characters = new();
        Paint(tree, device, content, characters, leftSpace - tree.Rect.Left, topSpace - tree.Rect.Top);

        DocSize size = new(Length.FromTwips(width), Length.FromTwips(height));
        return new FormulaPicture(
            new VectorImage
            {
                Content = content,
                ViewBox = new DocRect(new DocPoint(Length.Zero, Length.Zero), size),
                IntrinsicSize = size,
            },
            Length.FromTwips(tree.FormulaBaseline - tree.Rect.Top + topSpace),
            characters.ToString());
    }

    /// <summary>
    /// Whether a word means something in the formula language and is neither a function nor an operator,
    /// so that a text that happens to be it has to be quoted.
    /// </summary>
    /// <param name="word">The word.</param>
    public static bool IsReserved(string word)
        => FormulaTables.TryKeyword(word, out FormulaToken token)
           && token.Groups is not (FormulaTokenGroups.Function or FormulaTokenGroups.Oper);

    /// <summary>Whether the tree nests past what the passes below may recurse into.</summary>
    private static bool IsTooDeep(FormulaNode root)
    {
        Stack<(FormulaNode Node, int Depth)> pending = new([(root, 1)]);
        while (pending.TryPop(out (FormulaNode Node, int Depth) next))
        {
            if (next.Depth > FormulaNode.MaximumDepth) return true;
            foreach (FormulaNode? child in next.Node.Children)
            {
                if (child is not null) pending.Push((child, next.Depth + 1));
            }
        }

        return false;
    }

    private static void Paint(
        FormulaNode node, FormulaDevice device, DisplayList content, StringBuilder characters, long dx, long dy)
    {
        if (node.IsPhantom) return;

        OfficeOperation.Poll();
        FormulaRect rect = node.Rect;
        FormulaFont font = node.Font;
        Paint paint = Core.Graphics.Paint.Solid(Colour.FromRgb(font.Colour ?? 0));
        long border = font.BorderWidth;
        long left = rect.Left + dx;
        long top = rect.Top + dy;

        switch (node)
        {
            case FormulaTextNode text:
                if (text.Text.Length > 0)
                {
                    device.Draw(content, text.Text, font, left, top + rect.BaselineOffset, rect.Width, paint);
                    characters.Append(text.Text);
                }

                if (node is FormulaRootSignNode root)
                {
                    // The bar's thickness follows the sign's width, which does not grow with the radicand.
                    Fill(content, left + rect.Width, top + border, root.BodyWidth + border, rect.Width * 7 / 100, paint);
                }

                break;

            case FormulaBarNode:
                Fill(
                    content,
                    left + border - rect.ItalicLeftSpace,
                    top + border,
                    rect.ItalicWidth - (2 * border),
                    rect.Height - (2 * border),
                    paint);
                break;

            case FormulaDiagonalLineNode line:
                bool ascends = node.Token.Type == FormulaTokenType.Wideslash;
                long near = top + border;
                long far = top + rect.Height - border;
                content.StrokePath(
                    new GraphicsPath()
                        .MoveTo(At(left + border, ascends ? far : near))
                        .LineTo(At(left + rect.Width - border, ascends ? near : far)),
                    new Stroke(paint, Length.FromTwips(line.Thickness - (2 * border))));
                break;

            case FormulaBlankNode:
                break;

            default:
                foreach (FormulaNode? child in node.Children)
                {
                    if (child is not null) Paint(child, device, content, characters, dx, dy);
                }

                break;
        }
    }

    private static DocPoint At(long x, long y) => new(Length.FromTwips(x), Length.FromTwips(y));

    private static void Fill(DisplayList content, long x, long y, long width, long height, Paint paint)
    {
        if (width <= 0 || height <= 0) return;

        content.FillPath(
            GraphicsPath.Rectangle(new DocRect(
                At(x, y), new DocSize(Length.FromTwips(width), Length.FromTwips(height)))),
            paint);
    }
}
