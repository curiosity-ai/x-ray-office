using System.Globalization;
using System.Text;
using XRay.Office.Core.Graphics;
using XRay.Office.Core.Threading;
using XRay.Office.Core.Units;
using XRay.Office.Text.Fonts;
using XRay.Office.Vector.Formulas;
using Shouldly;

namespace XRay.Office.Vector.Tests.Formulas;

/// <summary>
/// A formula is laid out where LibreOffice Math puts it, to the twip.
/// </summary>
/// <remarks>
/// <c>formula-reference.txt</c> holds one formula per construct with its size, its texts (left, baseline,
/// characters, font height) and its filled rectangles, in twips, taken from the drawing LibreOffice 26.8.4.1
/// stores for it. Constructs drawn with a font other than Liberation Serif and OpenSymbol are left out: which
/// one that is depends on what is installed.
/// </remarks>
public sealed class FormulaRendererTests
{
    private static readonly Dictionary<string, (string Formula, List<string> Marks)> Reference = Read();

    private static readonly string[] OtherFamilies = ["Liberation Serif", "DejaVu Sans"];

    public static TheoryData<string> Constructs => [.. Reference.Keys];

    [Theory]
    [MemberData(nameof(Constructs))]
    public void AFormulaIsLaidOutAsLibreOfficeDoes(string construct)
    {
        RequireFonts();
        (string formula, List<string> marks) = Reference[construct];

        Marks(FormulaRenderer.Draw(formula).ShouldNotBeNull()).ShouldBe(marks);
    }

    [Fact]
    public void TheTextIsWhatIsDrawn()
        => FormulaRenderer.Draw("x = {- b ± sqrt {b ^ 2}} over {2 a}")!.Text.ShouldBe("x=−b±√b22a");

    /// <summary>
    /// Without OpenSymbol other fonts draw the signs, and no accent stands as a combining mark of its own, under
    /// which those fonts put a dotted circle.
    /// </summary>
    [Fact]
    public void AFormulaIsDrawnWithoutOpenSymbol()
    {
        string[] directories =
        [
            .. OtherFamilies.Select(family => SystemFontIndex.Shared.Best(family, 400, false)?.Path)
                .OfType<string>().Select(path => Path.GetDirectoryName(path)!).Distinct(),
        ];
        SystemFontResolver fonts = new(SystemFontIndex.Build(directories));
        if (directories.Length == 0 || fonts.Index.Has("OpenSymbol")) Assert.Skip("The fonts cannot be told apart.");

        FormulaPicture picture = FormulaRenderer
            .Draw("widevec x + sum from i to n {a over b} + left ( x right ) + sqrt y", null, fonts).ShouldNotBeNull();

        List<GlyphRun> runs = [.. picture.Image.Content.Commands.OfType<GlyphRunCommand>().Select(c => c.Run)];
        runs.ShouldNotContain(run => run.Font.FamilyName == "OpenSymbol");
        runs.SelectMany(run => run.Glyphs).ShouldAllBe(glyph => glyph.GlyphId != 0);
        runs.Single(run => run.Text == "\u20D7").Glyphs.Count.ShouldBe(1);
    }

    [Fact]
    public void ANestPastTheLimitIsDeclined()
    {
        foreach (string piece in new[] { "{", "sqrt ", "x ^ ", "left ( ", "a over ", "- ", "hat ", "bold ", "stack { " })
        {
            foreach (int depth in new[] { 100, 1000, 9000 })
            {
                string text = string.Concat(Enumerable.Repeat(piece, depth)) + "x";
                OnSmallStack(() => FormulaRenderer.Draw(text));
            }
        }

        FormulaRenderer.Draw(new string('{', 20_000)).ShouldBeNull();
        FormulaRenderer.Draw(new string('x', FormulaRenderer.MaximumLength + 1)).ShouldBeNull();
    }

    [Fact]
    public void AnyPrefixOfAFormulaIsDrawnOrDeclined()
    {
        foreach ((string formula, _) in Reference.Values)
        {
            for (int length = 0; length < formula.Length; length++) FormulaRenderer.Draw(formula[..length]);
        }
    }

    [Fact]
    public void DamagedFormulasAreDrawnOrDeclined()
    {
        string[] pieces =
        [
            "{", "}", "left", "right", "(", ")", "over", "^", "_", "from", "to", "matrix {", "#", "##", "stack {",
            "sqrt", "nroot", "size *9999", "size 99999", "size -5", "size +", "font", "color", "color hex", "color rgb 1",
            "\"", "\\", "&", "%", "%alpha", "~", "`", "newline", "lsub", "csup", "oper", "underbrace", "mline",
            "ital", "phantom", "wideslash", "alignl", "none", "\u0000", "\uD835", "\uDC00", "x", "1.5",
        ];
        Random random = new(20261222);
        List<string> formulas = [.. Reference.Values.Select(entry => entry.Formula)];

        for (int round = 0; round < 3000; round++)
        {
            StringBuilder text = new(formulas[random.Next(formulas.Count)]);
            for (int change = random.Next(1, 6); change > 0; change--)
            {
                int at = random.Next(text.Length + 1);
                if (random.Next(3) == 0 && at < text.Length) text.Remove(at, random.Next(1, Math.Min(6, text.Length - at) + 1));
                else text.Insert(at, " " + pieces[random.Next(pieces.Length)] + " ");
            }

            FormulaRenderer.Draw(text.ToString());
        }
    }

    [Fact]
    public void ALargeFormulaCanBeCancelled()
    {
        string row = string.Join(" # ", Enumerable.Repeat("{a over b}", 60));
        string matrix = "matrix { " + string.Join(" ## ", Enumerable.Repeat(row, 100)) + " }";
        using CancellationTokenSource source = new();

        Should.Throw<OperationCanceledException>(
            () => OfficeOperation.Run(
                () =>
                {
                    source.Cancel();
                    return FormulaRenderer.Draw(matrix);
                },
                source.Token));
    }

    /// <summary>Runs on the stack a thread has where it is smallest.</summary>
    private static void OnSmallStack(Action action)
    {
        Exception? failure = null;
        Thread thread = new(
            () =>
            {
                try { action(); }
                catch (Exception exception) { failure = exception; }
            },
            1024 * 1024);
        thread.Start();
        thread.Join();
        failure.ShouldBeNull();
    }

    private static void RequireFonts()
    {
        if (!SystemFontIndex.Shared.Has("OpenSymbol") || !SystemFontIndex.Shared.Has("Liberation Serif"))
            Assert.Skip("OpenSymbol and Liberation Serif are not both installed.");
    }

    private static List<string> Marks(FormulaPicture picture)
    {
        List<string> marks =
        [
            Invariant($"SIZE {Twips(picture.Image.IntrinsicSize.Width)} {Twips(picture.Image.IntrinsicSize.Height)}"),
        ];

        foreach (DrawingCommand command in picture.Image.Content.Commands)
        {
            switch (command)
            {
                case GlyphRunCommand { Run: var run }:
                    marks.Add(Invariant(
                        $"T {Twips(run.Origin.X)} {Twips(run.Origin.Y)} {run.Text} {Twips(run.FontSize)}"));
                    break;
                case FillCommand fill:
                    var points = fill.Path.Commands.Where(c => c.Verb != PathVerb.Close).Select(c => c.Point).ToList();
                    marks.Add(Invariant(
                        $"R {Twips(points.Min(p => p.X))} {Twips(points.Min(p => p.Y))} {Twips(points.Max(p => p.X))} {Twips(points.Max(p => p.Y))}"));
                    break;
            }
        }

        return marks;

        static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
        static long Twips(Length length) => (long)Math.Round(length.Emu / (double)Length.EmuPerTwip);
    }

    private static Dictionary<string, (string, List<string>)> Read()
    {
        Dictionary<string, (string, List<string>)> read = [];
        List<string> marks = [];
        foreach (string line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Formulas", "formula-reference.txt")))
        {
            if (line.StartsWith('#'))
            {
                string[] head = line[1..].Split('\t');
                read[head[0]] = (head[1], marks = []);
            }
            else
            {
                marks.Add(line);
            }
        }

        return read;
    }
}
