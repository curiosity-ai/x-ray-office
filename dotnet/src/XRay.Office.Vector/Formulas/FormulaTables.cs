using System.Collections.Frozen;
using System.Globalization;

namespace XRay.Office.Vector.Formulas;

/// <summary>The groups a token belongs to: <c>TG</c> (<c>starmath/inc/token.hxx</c>).</summary>
[Flags]
internal enum FormulaTokenGroups
{
    None = 0,
    Oper = 0x000001,
    Relation = 0x000002,
    Sum = 0x000004,
    Product = 0x000008,
    UnOper = 0x000010,
    Power = 0x000020,
    Attribute = 0x000040,
    Align = 0x000080,
    Function = 0x000100,
    Blank = 0x000200,
    LBrace = 0x000400,
    RBrace = 0x000800,
    Color = 0x001000,
    Font = 0x002000,
    Standalone = 0x004000,
    Limit = 0x010000,
    FontAttr = 0x020000,
}

/// <summary>One token: <c>SmToken</c>.</summary>
/// <param name="Type">What it is.</param>
/// <param name="Symbol">The character it is drawn with, or an empty string.</param>
/// <param name="Text">The text it was written with.</param>
/// <param name="Groups">The groups it belongs to.</param>
/// <param name="Level">Its precedence; 4 and above continues an expression.</param>
/// <param name="Colour">The colour a colour token names.</param>
internal readonly record struct FormulaToken(
    FormulaTokenType Type,
    string Symbol,
    string Text,
    FormulaTokenGroups Groups = FormulaTokenGroups.None,
    int Level = 0,
    uint Colour = 0);

/// <summary>A predefined <c>%name</c> symbol.</summary>
/// <param name="Text">The character.</param>
/// <param name="Set"><c>G</c>reek, <c>S</c>pecial or <c>A</c>rabic.</param>
/// <param name="IsItalicVariant">The <c>i</c>-prefixed twin every Greek symbol has.</param>
internal readonly record struct FormulaSymbol(string Text, char Set, bool IsItalicVariant);

/// <summary>The word tables of the formula language.</summary>
internal static partial class FormulaTables
{
    private static readonly char[] Separators = [' ', '\r', '\n'];

    private static readonly FrozenDictionary<string, FormulaToken> Keywords = ReadKeywords();
    private static readonly FrozenDictionary<string, FormulaToken> Colours = ReadColours();
    private static readonly FrozenDictionary<string, FormulaSymbol> Symbols = ReadSymbols();

    /// <summary>The keyword a word is, ignoring case: <c>GetTokenTableEntry</c>.</summary>
    public static bool TryKeyword(string word, out FormulaToken token) => Keywords.TryGetValue(word, out token);

    /// <summary>The colour a word names: <c>Identify_ColorName_Parser</c>.</summary>
    public static bool TryColour(string word, out FormulaToken token) => Colours.TryGetValue(word, out token);

    /// <summary>The symbol a <c>%name</c> stands for, the percent sign excluded.</summary>
    public static bool TrySymbol(string name, out FormulaSymbol symbol) => Symbols.TryGetValue(name, out symbol);

    private static IEnumerable<string[]> Rows(string data)
        => data.Split(Separators, StringSplitOptions.RemoveEmptyEntries).Select(row => row.Split('|'));

    private static string Character(string hex)
    {
        int code = int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return code == 0 ? string.Empty : char.ConvertFromUtf32(code);
    }

    private static FrozenDictionary<string, FormulaToken> ReadKeywords()
    {
        Dictionary<string, FormulaToken> words = new(StringComparer.OrdinalIgnoreCase);
        foreach (string[] row in Rows(KeywordData))
        {
            FormulaTokenGroups groups = FormulaTokenGroups.None;
            foreach (string group in row[3].Split('+')) groups |= Enum.Parse<FormulaTokenGroups>(group);

            words[row[0]] = new FormulaToken(
                Enum.Parse<FormulaTokenType>(row[1]),
                Character(row[2]),
                row[0],
                groups,
                int.Parse(row[4], CultureInfo.InvariantCulture));
        }

        return words.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static FrozenDictionary<string, FormulaToken> ReadColours()
    {
        Dictionary<string, FormulaToken> words = new(StringComparer.OrdinalIgnoreCase);
        foreach (string[] row in Rows(ColourData))
        {
            words[row[0]] = new FormulaToken(
                Enum.Parse<FormulaTokenType>(row[1]),
                string.Empty,
                row[0],
                FormulaTokenGroups.Color,
                0,
                uint.Parse(row[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }

        return words.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static FrozenDictionary<string, FormulaSymbol> ReadSymbols()
    {
        // `SmSymbolManager` compares names by case: `%alpha` and `%ALPHA` are two letters.
        Dictionary<string, FormulaSymbol> symbols = new(StringComparer.Ordinal);
        foreach (string[] row in Rows(SymbolData))
        {
            string text = Character(row[1]);
            symbols[row[0]] = new FormulaSymbol(text, row[2][0], false);
            if (row[2] == "G") symbols["i" + row[0]] = new FormulaSymbol(text, 'G', true);
        }

        return symbols.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
