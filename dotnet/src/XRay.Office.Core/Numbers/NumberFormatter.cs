using System.Globalization;
using System.Text;

namespace XRay.Office.Core.Numbers;

/// <summary>
/// Renders a stored cell value as the text a spreadsheet application would display for it.
/// </summary>
/// <remarks>
/// <para>
/// SpreadsheetML caches no display text — unlike ODF, which writes the rendered string beside
/// the value — so a date is nothing but a serial number until its format is applied. Producing
/// the same shape of content tree for both therefore means reimplementing the formatter, not
/// merely reading one.
/// </para>
/// <para>
/// Two things are deliberately out of scope, because both need a column width that extraction
/// does not have: the <c>###</c> a too-narrow numeric cell shows, and the way <c>General</c>
/// picks between fixed and scientific notation by how many characters fit. What is produced
/// here is what the cell shows at a width that fits it.
/// </para>
/// </remarks>
public static class NumberFormatter
{
    /// <summary>
    /// Where a <c>*c</c> fill directive expands, as it appears in a formatted string.
    /// </summary>
    /// <remarks>
    /// <para>
    /// LibreOffice's own convention, reproduced rather than invented: <c>SvNumberformat</c>
    /// writes <c>U+001B</c> followed by the fill character into the output string
    /// (<c>lcl_appendStarFillChar</c>, <c>svl/source/numbers/zformat.cxx:2200</c>) and Calc's
    /// cell output finds it by that escape, records the position and the character, removes
    /// the pair and pads at that point once it knows the column width
    /// (<c>ScDrawStringsVars::RepeatToFill</c>, <c>sc/source/ui/view/output2.cxx:572</c>).
    /// </para>
    /// <para>
    /// It is never in the string a caller sees unless that caller asked for it: LibreOffice
    /// passes a <c>bStarFlag</c> down the whole renderer and emits nothing when it is false,
    /// which is what keeps an accounting format's extracted text free of control characters.
    /// </para>
    /// </remarks>
    public const char FillMarker = '\u001B';

    /// <summary>
    /// What a <c>?</c> digit placeholder writes when there is no digit for it: a figure space,
    /// which is exactly as wide as a digit.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>cBlankDigit = 0x2007</c>, <c>svl/source/numbers/zformat.cxx:71</c> — "tdf#158890 use
    /// figure space for '?'" — and it is reached from all three places an unfilled placeholder is
    /// written: the integer run (<c>:4791</c>), the trailing decimals (<c>ImpNumberFill</c>,
    /// <c>:4623</c>) and a fraction's denominator (<c>:4935</c>). The point of the placeholder is
    /// that a column of <c># ??/??</c> lines up on its bar, and an ordinary blank is narrower than
    /// a digit in every proportional face, so a space lines nothing up.
    /// </para>
    /// <para>
    /// <strong>The two installed binaries disagree here, and this follows 26.2.4.2.</strong>
    /// Measured on <c>probes/chart-cat-reverse/numfmt.xlsx</c>, sixteen cells over seven codes:
    /// 26.2.4.2 writes <c>U+2007</c> for every unfilled <c>?</c> and 24.2.7.2 writes
    /// <c>U+0020</c> for every one of them — the blanked numerator and denominator of a fraction
    /// with no remainder included, where <c># ?/?</c> on 3 reads <c>3</c>, blank, figure space,
    /// blank, figure space against four plain blanks. Every figure in
    /// <c>NumberFormatterTests</c> used to be 24.2.7.2's answer and is 26.2.4.2's now, because
    /// 26.2.4.2 is what this tree is screened against.
    /// </para>
    /// </remarks>
    public const char BlankDigit = '\u2007';

    /// <summary>
    /// Formats a number through a format code.
    /// </summary>
    /// <param name="code">The parsed format code.</param>
    /// <param name="value">The stored value.</param>
    /// <param name="system">The workbook's date epoch, used only by date and time formats.</param>
    /// <param name="keepFillMarkers">
    /// Whether a <c>*c</c> fill directive leaves a <see cref="FillMarker"/> pair where it
    /// expands. False for extraction, which has no column to fill; true for a caller that owns
    /// a width and will expand it.
    /// </param>
    public static string Format(
        NumberFormatCode code, double value,
        SpreadsheetDateSystem system = SpreadsheetDateSystem.Date1900,
        bool keepFillMarkers = false)
    {
        ArgumentNullException.ThrowIfNull(code);

        NumberFormatSection section = code.SelectFor(value);

        // When the code supplies a subformat of its own for negatives, the minus sign is that
        // subformat's business — usually a literal, sometimes parentheses. Emitting one here
        // as well is how "-1,234.50" becomes "--1,234.50".
        bool suppressSign = code.Sections.Count >= 2 && value < 0;

        string rendered = Render(section, value, suppressSign, system);
        return keepFillMarkers ? rendered : WithoutFillMarkers(rendered);
    }

    /// <summary>
    /// Formats a string through a format code: the fourth subformat when the code has one.
    /// </summary>
    /// <inheritdoc cref="Format(NumberFormatCode, double, SpreadsheetDateSystem, bool)"
    ///     path="/param[@name='keepFillMarkers']"/>
    public static string Format(NumberFormatCode code, string text, bool keepFillMarkers = false)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(text);

        NumberFormatSection? section = code.SelectForText();
        if (section is null) return text;

        StringBuilder output = new();
        foreach (FormatToken token in section.Tokens)
        {
            switch (token.Kind)
            {
                case FormatTokenKind.TextPlaceholder or FormatTokenKind.GeneralPlaceholder:
                    output.Append(text);
                    break;
                case FormatTokenKind.Literal or FormatTokenKind.Fill:
                    output.Append(token.Text);
                    break;
                default:
                    break;
            }
        }

        string rendered = output.ToString();
        return keepFillMarkers ? rendered : WithoutFillMarkers(rendered);
    }

    /// <summary>Drops every <see cref="FillMarker"/> and the fill character after it.</summary>
    private static string WithoutFillMarkers(string rendered)
    {
        int at = rendered.IndexOf(FillMarker, StringComparison.Ordinal);
        if (at < 0) return rendered;

        StringBuilder output = new(rendered.Length);
        for (int i = 0; i < rendered.Length; i++)
        {
            if (rendered[i] != FillMarker) { output.Append(rendered[i]); continue; }
            i++;   // and the character it names
        }
        return output.ToString();
    }

    /// <summary>
    /// The <c>General</c> rendering of a number: as short as round-trips, without notation.
    /// </summary>
    /// <remarks>
    /// Fifteen significant digits, which is where a <see cref="double"/> stops being exactly
    /// decimal and is also what Calc shows in a wide enough column. Round-tripping at
    /// seventeen digits would surface floating-point noise — 0.1 + 0.2 as 0.30000000000000004
    /// — that no spreadsheet displays.
    /// </remarks>
    public static string General(double value)
    {
        if (double.IsNaN(value)) return "NaN";
        if (double.IsInfinity(value)) return value > 0 ? "INF" : "-INF";
        if (value == 0) return "0";

        // "G15" already writes a large or tiny magnitude as "1.2345E+20", with the sign and at
        // least two exponent digits — which is the same shape a spreadsheet shows, so no
        // rewriting is needed.
        return value.ToString("G15", CultureInfo.InvariantCulture);
    }

    private static string Render(
        NumberFormatSection section, double value, bool suppressSign, SpreadsheetDateSystem system)
    {
        switch (section.Kind)
        {
            case NumberFormatKind.General:
                return RenderGeneralSection(section, value, suppressSign);

            case NumberFormatKind.DateTime:
                return RenderDateTime(section, value, system);

            case NumberFormatKind.Number:
                return RenderNumber(section, value, suppressSign);

            default:
                // `@` is where a string goes, and a number under it is shown as `General` shows it:
                // a cell formatted as Text that holds a number still displays the number.
                // `SvNumberformat::GetOutputString` hands a `TEXT` format's number to
                // `ImpGetOutputStandard` (`svl/source/numbers/zformat.cxx`:2526), literals and all.
                foreach (FormatToken token in section.Tokens)
                {
                    if (token.Kind is FormatTokenKind.TextPlaceholder) return General(value);
                }

                // A subformat of nothing but literals shows them; that is what a format such as
                // "TRUE";"TRUE";"FALSE" relies on.
                return RenderLiteralsOnly(section);
        }
    }

    private static string RenderLiteralsOnly(NumberFormatSection section)
    {
        StringBuilder output = new();
        foreach (FormatToken token in section.Tokens)
        {
            if (token.Kind is FormatTokenKind.Literal or FormatTokenKind.Fill) output.Append(token.Text);
        }
        return output.ToString();
    }

    private static string RenderGeneralSection(
        NumberFormatSection section, double value, bool suppressSign)
    {
        double effective = suppressSign ? Math.Abs(value) : value;
        StringBuilder output = new();
        foreach (FormatToken token in section.Tokens)
        {
            switch (token.Kind)
            {
                case FormatTokenKind.GeneralPlaceholder:
                    output.Append(General(effective));
                    break;
                case FormatTokenKind.Literal or FormatTokenKind.Fill:
                    output.Append(token.Text);
                    break;
                default:
                    break;
            }
        }
        return output.Length == 0 ? General(effective) : output.ToString();
    }

    // ---- numbers -----------------------------------------------------------------------

    private static string RenderNumber(NumberFormatSection section, double value, bool suppressSign)
    {
        IReadOnlyList<FormatToken> tokens = section.Tokens;

        double scaled = value;
        for (int i = 0; i < section.PercentCount; i++) scaled *= 100.0;
        for (int i = 0; i < section.ThousandScale; i++) scaled /= 1000.0;

        bool negative = scaled < 0 || (scaled == 0 && double.IsNegative(scaled));
        double magnitude = Math.Abs(scaled);

        int slash = IndexOf(tokens, FormatTokenKind.Slash);
        int exponent = IndexOf(tokens, FormatTokenKind.Exponent);
        int point = IndexOf(tokens, FormatTokenKind.DecimalPoint);

        bool signed = negative && !suppressSign;
        if (slash >= 0 && !signed && Math.Floor(magnitude) > MaximumFractionWhole) return FormatError;

        StringBuilder output = new();
        if (signed && slash < 0) output.Append('-');

        if (slash >= 0) RenderFraction(tokens, slash, magnitude, signed, output);
        else if (exponent >= 0) RenderScientific(tokens, exponent, point, magnitude, output);
        else RenderFixed(tokens, point, magnitude, output);

        return output.ToString();
    }

    private static void RenderFixed(
        IReadOnlyList<FormatToken> tokens, int point, double magnitude, StringBuilder output)
    {
        int decimals = CountPlaceholders(tokens, point < 0 ? tokens.Count : point + 1, tokens.Count);
        string rounded = Round(magnitude, decimals);

        int dot = rounded.IndexOf('.', StringComparison.Ordinal);
        string integerDigits = dot < 0 ? rounded : rounded[..dot];
        string decimalDigits = dot < 0 ? string.Empty : rounded[(dot + 1)..];

        bool afterPoint = false;
        int decimalCursor = 0;
        int pointPosition = -1;

        for (int i = 0; i < tokens.Count; i++)
        {
            FormatToken token = tokens[i];
            switch (token.Kind)
            {
                case FormatTokenKind.Literal or FormatTokenKind.Fill:
                    output.Append(token.Text);
                    break;

                case FormatTokenKind.DecimalPoint:
                    afterPoint = true;
                    pointPosition = output.Length;
                    output.Append('.');
                    break;

                case FormatTokenKind.Digits when !afterPoint:
                    output.Append(FormatIntegerPart(token, integerDigits));
                    break;

                case FormatTokenKind.Digits:
                    output.Append(FormatDecimalPart(token, decimalDigits, ref decimalCursor));
                    break;

                default:
                    break;
            }
        }

        // A format such as "#.##" holding a whole number produces nothing after the point, and
        // a trailing separator with no decimals behind it is not what the cell shows.
        if (pointPosition >= 0 && pointPosition == output.Length - 1) output.Length = pointPosition;
    }

    /// <summary>
    /// Rounds a non-negative magnitude to a number of decimals and writes it out in full.
    /// </summary>
    /// <remarks>
    /// The midpoint is what needs stating: a spreadsheet rounds a half <em>away from zero</em>,
    /// so 4.5 under <c>0</c> shows 5. LibreOffice does this with
    /// <c>rtl_math_RoundingMode_Corrected</c>, which is literally
    /// <c>approxFloor(value + 0.5)</c> on the magnitude (<c>sal/rtl/math.cxx:483</c>). .NET's
    /// own <c>"F0"</c> is IEEE-correct instead and rounds a half to even, which turns the same
    /// 4.5 into 4 while leaving 5.5 as 6 — so it disagrees on half the values that land exactly
    /// on a midpoint and agrees on the other half, which is not the kind of error a spot check
    /// finds.
    /// </remarks>
    private static string Round(double magnitude, int decimals)
    {
        int places = Math.Clamp(decimals, 0, 15);
        double rounded = Math.Round(magnitude, places, MidpointRounding.AwayFromZero);
        return rounded.ToString(
            "F" + places.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    private static void RenderScientific(
        IReadOnlyList<FormatToken> tokens, int exponentIndex, int point, double magnitude,
        StringBuilder output)
    {
        int mantissaIntegerDigits = Math.Max(1, CountPlaceholders(tokens, 0, point < 0 ? exponentIndex : point));
        int mantissaDecimals = point < 0
            ? 0
            : CountPlaceholders(tokens, point + 1, exponentIndex);

        int exponent = 0;
        double mantissa = magnitude;
        if (magnitude != 0)
        {
            exponent = (int)Math.Floor(Math.Log10(magnitude));
            // Engineering notation: "##0.0E+0" keeps the exponent a multiple of three by
            // letting the mantissa grow to three integer digits. With a single integer
            // placeholder this is a no-op and the mantissa stays in [1, 10).
            exponent -= Mod(exponent, mantissaIntegerDigits);
            mantissa = magnitude / Math.Pow(10, exponent);

            // Rounding the mantissa can carry it past its digit budget: 9.99 to two decimals
            // with one integer digit becomes 10.0, which needs the exponent bumped.
            double limit = Math.Pow(10, mantissaIntegerDigits);
            if (Math.Round(mantissa, mantissaDecimals) >= limit)
            {
                exponent += mantissaIntegerDigits;
                mantissa = magnitude / Math.Pow(10, exponent);
            }
        }

        string rounded = Round(mantissa, mantissaDecimals);
        int dot = rounded.IndexOf('.', StringComparison.Ordinal);
        string integerDigits = dot < 0 ? rounded : rounded[..dot];
        string decimalDigits = dot < 0 ? string.Empty : rounded[(dot + 1)..];

        bool afterPoint = false;
        bool afterExponent = false;
        int decimalCursor = 0;

        for (int i = 0; i < tokens.Count; i++)
        {
            FormatToken token = tokens[i];
            switch (token.Kind)
            {
                case FormatTokenKind.Literal or FormatTokenKind.Fill:
                    output.Append(token.Text);
                    break;

                case FormatTokenKind.DecimalPoint:
                    afterPoint = true;
                    output.Append('.');
                    break;

                case FormatTokenKind.Exponent:
                    afterExponent = true;
                    output.Append('E');
                    if (exponent < 0) output.Append('-');
                    else if (token.Flag) output.Append('+');
                    break;

                case FormatTokenKind.Digits when afterExponent:
                    output.Append(Math.Abs(exponent).ToString(
                        CultureInfo.InvariantCulture).PadLeft(CountZeros(token.Text), '0'));
                    break;

                case FormatTokenKind.Digits when afterPoint:
                    output.Append(FormatDecimalPart(token, decimalDigits, ref decimalCursor));
                    break;

                case FormatTokenKind.Digits:
                    output.Append(FormatIntegerPart(token, integerDigits));
                    break;

                default:
                    break;
            }
        }
    }

    /// <summary>What a value a format cannot show reads as, <c>ImpSvNumberformatScan::sErrStr</c>.</summary>
    private const string FormatError = "#FMT";

    /// <summary>The largest integral part a fraction format shows, <c>D_MAX_U_INT32</c>.</summary>
    /// <remarks>
    /// <para>
    /// <c>SvNumberformat::ImpGetFractionOutput</c> (<c>svl/source/numbers/zformat.cxx</c>:2947-2954)
    /// writes <c>#FMT</c> past it, with the format's literals and the sign gone too.
    /// </para>
    /// <para>
    /// A negative value that writes its own minus is exempt. 26.8 compares the signed value, so
    /// -5000000000 under <c># ?/?</c> is written out in full; upstream's 9d756584c00 compares the
    /// magnitude, and 26.8.4.1 does not have it. A negative value under a subformat of its own
    /// reaches the check already unsigned and does read <c>#FMT</c>.
    /// </para>
    /// </remarks>
    private const double MaximumFractionWhole = uint.MaxValue;

    /// <summary>
    /// Writes a fraction: the integral part, the blank before the numerator, and the fraction.
    /// </summary>
    /// <remarks>
    /// <c>SvNumberformat::ImpGetFractionOutput</c> (<c>svl/source/numbers/zformat.cxx</c>:2931-3075).
    /// A value with nothing left over hides its fraction only where the format keeps an integral
    /// part and states no <c>0</c> in the fraction: <c># ?/8</c> on 3 reads <c>3</c> and blanks,
    /// <c># ?/8</c>'s own 8 included, while <c>0 0/0</c> reads <c>3 0/1</c> and <c>?/4</c> on
    /// nothing reads <c>0/4</c>. The blanks a hidden fraction leaves are there for a <c>?</c> to
    /// line up on, so a format of <c>#</c> alone leaves none.
    /// </remarks>
    private static void RenderFraction(
        IReadOnlyList<FormatToken> tokens, int slash, double magnitude, bool signed, StringBuilder output)
    {
        int numeratorIndex = PreviousDigits(tokens, slash);
        int wholeIndex = numeratorIndex < 0 ? -1 : PreviousDigits(tokens, numeratorIndex);
        int denominatorIndex = NextDigits(tokens, slash);
        (int fixedDenominator, int fixedFirst, int fixedLast) = LiteralDenominator(tokens, slash);
        if (fixedDenominator > 0) denominatorIndex = -1;

        string wholeFormat = wholeIndex < 0 ? string.Empty : tokens[wholeIndex].Text;
        string numeratorFormat = numeratorIndex < 0 ? string.Empty : tokens[numeratorIndex].Text;
        string denominatorFormat = denominatorIndex < 0 ? string.Empty : tokens[denominatorIndex].Text;

        double whole = Math.Floor(magnitude);
        (long numerator, long denominator) = fixedDenominator > 0
            ? (NearestNumerator(magnitude - whole, fixedDenominator), fixedDenominator)
            : BestFraction(magnitude - whole, (long)Math.Pow(10, Math.Clamp(denominatorFormat.Length, 1, 9)) - 1);

        // Rounding can push the fraction to a whole unit: 2.999 over a maximum of 9 is 3.
        if (numerator >= denominator)
        {
            whole++;
            numerator = 0;
            if (fixedDenominator == 0) denominator = 1;
        }

        if (wholeIndex < 0)
        {
            numerator += (long)whole * denominator;
            whole = 0;
        }

        // Not "-0": the sign goes with a value that rounds to nothing.
        if (signed && (numerator != 0 || whole != 0)) output.Append('-');

        bool hidden = wholeIndex >= 0 && numerator == 0
                      && !numeratorFormat.Contains('0')
                      && (fixedDenominator > 0 || !denominatorFormat.Contains('0'));
        bool aligned = numeratorFormat.Contains('?') || denominatorFormat.Contains('?');
        bool blankKept = hidden
            ? aligned || wholeFormat.Contains('?')
            : whole != 0 || wholeFormat.Contains('0') || wholeFormat.Contains('?')
              || numeratorFormat.Contains('?');

        for (int i = 0; i < tokens.Count; i++)
        {
            FormatToken token = tokens[i];

            if (i >= fixedFirst && i <= fixedLast)
            {
                // What stands around the literal denominator is ordinary text.
                string text = token.Text;
                int start = i == fixedFirst ? text.Length - text.TrimStart(' ').Length : 0;
                int end = start;
                while (end < text.Length && char.IsAsciiDigit(text[end])) end++;

                output.Append(text, 0, start);
                if (!hidden) output.Append(text, start, end - start);
                output.Append(text, end, text.Length - end);
                continue;
            }

            switch (token.Kind)
            {
                // The blank between the integral part and the numerator, which goes when either
                // side of it has gone and no `?` asks for the column to be kept.
                case FormatTokenKind.Literal when wholeIndex >= 0 && i == numeratorIndex - 1 && !blankKept:
                    output.Append(token.Text.TrimEnd(' '));
                    break;

                case FormatTokenKind.Literal or FormatTokenKind.Fill:
                    output.Append(token.Text);
                    break;

                case FormatTokenKind.Slash:
                    if (!hidden) output.Append('/');
                    else if (aligned) output.Append(' ');
                    break;

                case FormatTokenKind.Digits when i == wholeIndex:
                {
                    string laid = FillPlaceholders(
                        token.Text,
                        whole == 0 && numerator != 0
                            ? string.Empty
                            : whole.ToString("F0", CultureInfo.InvariantCulture));
                    output.Append(token.Flag ? Group(laid) : laid);
                    break;
                }

                case FormatTokenKind.Digits when i == numeratorIndex:
                    output.Append(FillPlaceholders(
                        token.Text,
                        hidden ? string.Empty : numerator.ToString(CultureInfo.InvariantCulture)));
                    break;

                // The denominator is the one run padded on the *right*: LibreOffice passes
                // bInsertRightBlank for it alone and calls that "left alignment of
                // denominator" (svl/source/numbers/zformat.cxx, ImpNumberFill). So a column
                // of "# ??/??" lines up on the bar with the denominators hard against it —
                // "1/4 " rather than "1/ 4".
                case FormatTokenKind.Digits when i == denominatorIndex:
                    output.Append(hidden
                        ? FillPlaceholders(token.Text, string.Empty)
                        : PadDenominator(token, denominator));
                    break;

                default:
                    break;
            }
        }
    }

    /// <summary>
    /// Digits laid into a placeholder run from the right: a <c>0</c> left over writes a zero, a
    /// <c>?</c> a <see cref="BlankDigit"/> and a <c>#</c> nothing.
    /// </summary>
    /// <remarks>
    /// <c>SvNumberformat::ImpNumberFill</c>. Unlike <see cref="FormatIntegerPart"/> it keeps a
    /// lone zero it is handed, which is what makes a numerator of nothing read <c>0/4</c>.
    /// </remarks>
    private static string FillPlaceholders(string placeholders, string digits)
    {
        StringBuilder laid = new();
        for (int i = 0; i < placeholders.Length - digits.Length; i++)
        {
            if (placeholders[i] == '0') laid.Append('0');
            else if (placeholders[i] == '?') laid.Append(BlankDigit);
        }

        return laid.Append(digits).ToString();
    }

    /// <summary>The nearest numerator over a stated denominator, a tie going down.</summary>
    /// <remarks><c>SvNumberformat::ImpGetFractionElements</c>, <c>zformat.cxx</c>:2870-2881.</remarks>
    private static long NearestNumerator(double fraction, int denominator)
    {
        long numerator = (long)Math.Floor(fraction * denominator);
        double below = fraction - ((double)numerator / denominator);
        double above = ((double)(numerator + 1) / denominator) - fraction;
        return below > above ? numerator + 1 : numerator;
    }

    /// <summary>
    /// Lays the denominator into its placeholder run, padding on the right with
    /// <see cref="BlankDigit"/> where the run is wider and the placeholder is <c>?</c>.
    /// </summary>
    private static string PadDenominator(FormatToken token, long denominator)
    {
        string placeholders = token.Text;
        string digits = denominator.ToString(CultureInfo.InvariantCulture);

        // The digits fill the run from the right, so the placeholders left unfilled are the
        // leading ones — a `0` among them still writes a leading zero, only a `?` moves.
        int zeros = 0;
        int spaces = 0;
        for (int i = 0; i < placeholders.Length - digits.Length; i++)
        {
            if (placeholders[i] == '0') zeros++;
            else if (placeholders[i] == '?') spaces++;
        }

        string body = zeros > 0 ? digits.PadLeft(digits.Length + zeros, '0') : digits;
        return spaces > 0 ? body + new string(BlankDigit, spaces) : body;
    }

    /// <summary>
    /// The closest fraction with a denominator no larger than <paramref name="maximum"/>.
    /// </summary>
    /// <remarks>
    /// A continued-fraction expansion rather than a search: it reaches the best approximation
    /// in a handful of steps where scanning every denominator would take up to 10^n of them,
    /// and a format may ask for four digits. The step that would pass the maximum is replaced by
    /// the collateral fraction when that is nearer, which is what makes 0.01 over two digits
    /// 1/99 rather than nothing (<c>SvNumberformat::ImpGetFractionElements</c>,
    /// <c>svl/source/numbers/zformat.cxx</c>:2882-2925).
    /// </remarks>
    /// <param name="value">The fractional part, from 0 up to 1.</param>
    /// <param name="maximum">The largest denominator the format has room for.</param>
    private static (long Numerator, long Denominator) BestFraction(double value, long maximum)
    {
        long numerator = 0, denominator = 1;
        long previousNumerator = 1, previousDenominator = 0;
        double remainder = value;

        while (remainder > 0)
        {
            double inverse = 1.0 / remainder;
            double partial = Math.Floor(inverse);
            remainder = inverse - partial;

            if ((partial * denominator) + previousDenominator <= maximum)
            {
                long term = (long)partial;
                (numerator, previousNumerator) = ((term * numerator) + previousNumerator, numerator);
                (denominator, previousDenominator) =
                    ((term * denominator) + previousDenominator, denominator);
                continue;
            }

            long collateral = (maximum - previousDenominator) / denominator;
            if (2.0 * collateral >= partial)
            {
                long nearNumerator = (collateral * numerator) + previousNumerator;
                long nearDenominator = (collateral * denominator) + previousDenominator;
                double sign = numerator > value * denominator ? 1.0 : -1.0;
                double difference =
                    ((double)((numerator * nearDenominator) + (denominator * nearNumerator)))
                    - (2.0 * ((double)(denominator * nearDenominator)) * value);

                if (sign * difference > 0) (numerator, denominator) = (nearNumerator, nearDenominator);
            }

            break;
        }

        return (numerator, denominator);
    }

    /// <summary>
    /// The denominator a format states in digits, and the tokens it is written across.
    /// </summary>
    /// <remarks>
    /// A <c>0</c> after another digit belongs to the number and is not a placeholder, so
    /// <c># ??/10</c> is tenths and <c># ??/100</c> hundredths; the tokeniser has already split
    /// them into the literal <c>1</c> and a run of <c>0</c>.
    /// </remarks>
    /// <returns>The denominator with its first and last token, or zero and an empty range.</returns>
    private static (int Value, int First, int Last) LiteralDenominator(
        IReadOnlyList<FormatToken> tokens, int slash)
    {
        StringBuilder digits = new();
        int first = -1, last = -1;

        for (int i = slash + 1; i < tokens.Count; i++)
        {
            FormatToken token = tokens[i];
            bool zeros = token.Kind == FormatTokenKind.Digits && digits.Length > 0
                         && !token.Text.AsSpan().ContainsAnyExcept('0');
            if (token.Kind != FormatTokenKind.Literal && !zeros) break;

            ReadOnlySpan<char> text = digits.Length == 0 ? token.Text.AsSpan().TrimStart(' ') : token.Text;
            int taken = 0;
            while (taken < text.Length && char.IsAsciiDigit(text[taken])) taken++;
            if (taken == 0)
            {
                // `?/ 8`: the blank before the denominator is a token of its own.
                if (digits.Length == 0 && text.IsEmpty) continue;
                break;
            }

            if (first < 0) first = i;
            digits.Append(text[..taken]);
            last = i;
            if (taken < text.Length) break;
        }

        return int.TryParse(digits.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out int value)
               && value > 0
            ? (value, first, last)
            : (0, -1, -2);
    }

    /// <summary>
    /// Lays a run of digits into a placeholder run, right-aligned.
    /// </summary>
    /// <remarks>
    /// The three placeholders differ only in what they do when there is no digit to show:
    /// <c>0</c> writes a zero, <c>?</c> writes a <see cref="BlankDigit"/> so that columns of
    /// fractions line up on their bars, and <c>#</c> writes nothing. Digits beyond the run's width are never dropped — a format
    /// narrower than its value still shows the value.
    /// </remarks>
    private static string FormatIntegerPart(FormatToken token, string digits)
    {
        string placeholders = token.Text;

        int zeros = 0;
        foreach (char c in placeholders)
        {
            if (c == '0') zeros++;
        }

        string body = digits.TrimStart('0');
        if (body.Length < zeros) body = body.PadLeft(zeros, '0');

        StringBuilder output = new();
        for (int i = 0; i < placeholders.Length - body.Length; i++)
        {
            if (placeholders[i] == '?') output.Append(BlankDigit);
        }
        output.Append(body);

        string laid = output.ToString();
        return token.Flag ? Group(laid) : laid;
    }

    private static string FormatDecimalPart(FormatToken token, string digits, ref int cursor)
    {
        string placeholders = token.Text;
        StringBuilder output = new();

        for (int i = 0; i < placeholders.Length; i++, cursor++)
        {
            char digit = cursor < digits.Length ? digits[cursor] : '0';
            switch (placeholders[i])
            {
                case '0':
                    output.Append(digit);
                    break;
                case '?':
                    output.Append(RemainingIsZero(digits, cursor) ? BlankDigit : digit);
                    break;
                default:
                    if (RemainingIsZero(digits, cursor)) return output.ToString();
                    output.Append(digit);
                    break;
            }
        }
        return output.ToString();

        static bool RemainingIsZero(string digits, int from)
        {
            for (int i = from; i < digits.Length; i++)
            {
                if (digits[i] != '0') return false;
            }
            return true;
        }
    }

    /// <summary>Inserts thousands separators among the digits of an already laid-out run.</summary>
    private static string Group(string laid)
    {
        int lastDigit = laid.Length - 1;
        while (lastDigit >= 0 && !char.IsAsciiDigit(laid[lastDigit])) lastDigit--;
        if (lastDigit < 0) return laid;

        int firstDigit = 0;
        while (firstDigit <= lastDigit && !char.IsAsciiDigit(laid[firstDigit])) firstDigit++;

        StringBuilder output = new();
        output.Append(laid, 0, firstDigit);
        int count = lastDigit - firstDigit + 1;
        for (int i = 0; i < count; i++)
        {
            if (i > 0 && (count - i) % 3 == 0) output.Append(',');
            output.Append(laid[firstDigit + i]);
        }
        output.Append(laid, lastDigit + 1, laid.Length - lastDigit - 1);
        return output.ToString();
    }

    // ---- dates and times ---------------------------------------------------------------

    private static readonly string[] MonthNames =
    [
        "January", "February", "March", "April", "May", "June",
        "July", "August", "September", "October", "November", "December",
    ];

    private static readonly string[] MonthAbbreviations =
    [
        "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec",
    ];

    private static readonly string[] DayNames =
    [
        "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday",
    ];

    private static readonly string[] DayAbbreviations =
    [
        "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat",
    ];

    /// <summary>
    /// What <c>NNNN</c> puts after the day name.
    /// </summary>
    /// <remarks>
    /// <c>LocaleDataWrapper::getLongDateDayOfWeekSep</c>, read out of the rendered page rather
    /// than out of the locale data: both installed binaries draw <c>Sunday, </c> for <c>nnnn</c>
    /// and <c>Sunday</c> for <c>aaaa</c> on the same serial.
    /// </remarks>
    private const string LongDayOfWeekSeparator = ", ";

    private static string RenderDateTime(
        NumberFormatSection section, double value, SpreadsheetDateSystem system)
    {
        DateTime? moment = SpreadsheetDate.FromSerial(value, system);
        if (moment is null) return General(value);

        DateTime when = moment.Value;
        when = TruncateToPrecision(when, section);

        StringBuilder output = new();
        bool twelveHour = section.TwelveHour;

        foreach (FormatToken token in section.Tokens)
        {
            switch (token.Kind)
            {
                // A date format's separators arrive as the same tokens a numeric one uses:
                // "m/d/yyyy" tokenises its slashes as fraction bars and "m,d" its comma as a
                // scaling one. In a date they are punctuation, and dropping them turns
                // 7/30/2026 into 7302026.
                case FormatTokenKind.Literal or FormatTokenKind.Fill
                    or FormatTokenKind.Slash or FormatTokenKind.ScaleComma:
                    output.Append(token.Text);
                    break;

                case FormatTokenKind.DecimalPoint:
                    output.Append('.');
                    break;

                case FormatTokenKind.Digits:
                    // Only sub-second digits can follow a decimal point in a time format.
                    output.Append(FractionalSeconds(when, token.Text.Length));
                    break;

                case FormatTokenKind.AmPm:
                    output.Append(when.Hour < 12
                        ? token.Flag ? "AM" : "A"
                        : token.Flag ? "PM" : "P");
                    break;

                case FormatTokenKind.Elapsed:
                    output.Append(Elapsed(value, token.Symbol, token.Count));
                    break;

                case FormatTokenKind.DateTime:
                    output.Append(DateField(when, token.Symbol, token.Count, twelveHour));
                    break;

                default:
                    break;
            }
        }
        return output.ToString();
    }

    /// <summary>
    /// Drops the time detail a clock format does not show.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Truncation, not rounding, and the difference is visible: 05:35:31 under <c>hh:mm</c>
    /// reads 05:35 and not 05:36. That is LibreOffice's rule and it is a deliberate one —
    /// <c>tools::Time::GetClock</c> says so in as many words ("do not round values
    /// (specifically not up), but truncate to the next magnitude, so 23:59:59.99 is still
    /// 23:59:59 and not 24:00:00 (or even 00:00:00 which Excel does)",
    /// <c>tools/source/datetime/ttime.cxx:217</c>).
    /// </para>
    /// <para>
    /// Excel rounds instead, and following it would put 24:00:00 or midnight on the page for a
    /// value a second short of the day. Since a rendering comparison is against LibreOffice,
    /// and since the two only disagree in the last displayed digit of a value the file did not
    /// round either, LibreOffice's rule is the one reproduced. Measured on
    /// <c>sc/qa/unit/data/xls/formats.xls</c>, whose Sheet3 holds 05:35:31.2 under
    /// <c>hh:mm</c>: rounding shows 05:36 where LibreOffice's render shows 05:35.
    /// </para>
    /// <para>
    /// A serial has already been rounded to the millisecond by
    /// <see cref="SpreadsheetDate.FromSerial"/>, which is what keeps a stored 14:30 —
    /// 0.604166666… — from truncating to 14:29:59.
    /// </para>
    /// </remarks>
    private static DateTime TruncateToPrecision(DateTime when, NumberFormatSection section)
    {
        bool hasSeconds = false;
        bool hasSubSeconds = false;
        bool sawPoint = false;

        foreach (FormatToken token in section.Tokens)
        {
            if (token.Kind == FormatTokenKind.DecimalPoint) { sawPoint = true; continue; }
            if (token.Kind == FormatTokenKind.Digits && sawPoint) hasSubSeconds = true;
            if ((token.Kind == FormatTokenKind.DateTime || token.Kind == FormatTokenKind.Elapsed)
                && token.Symbol == 's')
                hasSeconds = true;
        }

        if (hasSubSeconds) return when;
        if (hasSeconds) return when.AddMilliseconds(-when.Millisecond);

        return when.AddSeconds(-when.Second).AddMilliseconds(-when.Millisecond);
    }

    private static string FractionalSeconds(DateTime when, int digits)
    {
        double fraction = when.Millisecond / 1000.0;
        string text = fraction.ToString(
            "F" + Math.Min(digits, 3).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        int dot = text.IndexOf('.', StringComparison.Ordinal);
        string decimals = dot < 0 ? string.Empty : text[(dot + 1)..];
        return decimals.PadRight(digits, '0')[..digits];
    }

    private static string Elapsed(double serial, char unit, int digits)
    {
        TimeSpan span = SpreadsheetDate.ToTimeOfDay(serial, keepWholeDays: true);
        double total = unit switch
        {
            'h' => Math.Floor(span.TotalHours),
            'm' => Math.Floor(span.TotalMinutes),
            _ => Math.Floor(span.TotalSeconds),
        };
        return total.ToString("F0", CultureInfo.InvariantCulture)
                    .PadLeft(digits, '0');
    }

    private static string DateField(DateTime when, char symbol, int count, bool twelveHour)
        => symbol switch
        {
            'y' => count <= 2
                ? (when.Year % 100).ToString("D2", CultureInfo.InvariantCulture)
                : when.Year.ToString("D4", CultureInfo.InvariantCulture),

            // 'm' is a month here; the parser has already rewritten minutes to 'n'.
            'm' => count switch
            {
                1 => when.Month.ToString(CultureInfo.InvariantCulture),
                2 => when.Month.ToString("D2", CultureInfo.InvariantCulture),
                3 => MonthAbbreviations[when.Month - 1],
                4 => MonthNames[when.Month - 1],
                _ => MonthNames[when.Month - 1][..1],
            },

            'n' => count <= 1
                ? when.Minute.ToString(CultureInfo.InvariantCulture)
                : when.Minute.ToString("D2", CultureInfo.InvariantCulture),

            'd' => count switch
            {
                1 => when.Day.ToString(CultureInfo.InvariantCulture),
                2 => when.Day.ToString("D2", CultureInfo.InvariantCulture),
                3 => DayAbbreviations[(int)when.DayOfWeek],
                _ => DayNames[(int)when.DayOfWeek],
            },

            'h' => Hour(when, twelveHour, count),

            // The day-name keys. See NumberFormatSection.DayNameRun for how the count is
            // spelled and for the calendar switch this does not reproduce.
            'w' => count switch
            {
                3 => DayAbbreviations[(int)when.DayOfWeek],
                4 => DayNames[(int)when.DayOfWeek],
                _ => DayNames[(int)when.DayOfWeek] + LongDayOfWeekSeparator,
            },

            's' => count <= 1
                ? when.Second.ToString(CultureInfo.InvariantCulture)
                : when.Second.ToString("D2", CultureInfo.InvariantCulture),

            // 'g' and 'e' are era and era-year in Far Eastern calendars; without calendar
            // support the Gregorian year is the honest answer.
            'e' => when.Year.ToString("D4", CultureInfo.InvariantCulture),

            _ => string.Empty,
        };

    private static string Hour(DateTime when, bool twelveHour, int count)
    {
        int hour = when.Hour;
        if (twelveHour)
        {
            hour %= 12;
            if (hour == 0) hour = 12;
        }
        return count <= 1
            ? hour.ToString(CultureInfo.InvariantCulture)
            : hour.ToString("D2", CultureInfo.InvariantCulture);
    }

    // ---- token helpers -----------------------------------------------------------------

    private static int IndexOf(IReadOnlyList<FormatToken> tokens, FormatTokenKind kind)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind == kind) return i;
        }
        return -1;
    }

    private static int PreviousDigits(IReadOnlyList<FormatToken> tokens, int from)
    {
        for (int i = from - 1; i >= 0; i--)
        {
            if (tokens[i].Kind == FormatTokenKind.Digits) return i;
        }
        return -1;
    }

    private static int NextDigits(IReadOnlyList<FormatToken> tokens, int from)
    {
        for (int i = from + 1; i < tokens.Count; i++)
        {
            if (tokens[i].Kind == FormatTokenKind.Digits) return i;
            if (tokens[i].Kind != FormatTokenKind.Literal) break;
        }
        return -1;
    }

    private static int CountPlaceholders(IReadOnlyList<FormatToken> tokens, int start, int end)
    {
        int count = 0;
        for (int i = Math.Max(0, start); i < Math.Min(end, tokens.Count); i++)
        {
            if (tokens[i].Kind == FormatTokenKind.Digits) count += tokens[i].Text.Length;
        }
        return count;
    }

    private static int CountZeros(string placeholders)
    {
        int count = 0;
        foreach (char c in placeholders)
        {
            if (c == '0') count++;
        }
        return Math.Max(count, 1);
    }

    private static int Mod(int value, int modulus)
    {
        if (modulus <= 0) return 0;
        int remainder = value % modulus;
        return remainder < 0 ? remainder + modulus : remainder;
    }
}
