using XRay.Office.WordProcessing.Layout;

namespace XRay.Office.WordProcessing.Rtf;

public sealed partial class RtfDocumentReader
{
    /// <summary>A list has nine levels, and a file that opens more is not believed.</summary>
    private const int MaximumListLevels = 9;

    /// <summary>Each <c>\listid</c>'s levels' justifications.</summary>
    private readonly Dictionary<int, List<LabelJustification>> _listLevels = [];

    /// <summary>The <c>\listid</c> each <c>\ls</c> stands for.</summary>
    private readonly Dictionary<int, int> _listOverrides = [];

    /// <summary>The levels of the <c>{\list}</c> being read, or null outside one.</summary>
    private List<LabelJustification>? _openList;

    private int _openOverride;

    /// <summary>
    /// Reads one word of <c>{\*\listtable}</c> or <c>{\*\listoverridetable}</c>.
    /// </summary>
    /// <remarks>
    /// Only what <c>{\listtext}</c> cannot say: the label itself comes from there, drawn as the writer drew it,
    /// and which side of the first line's start it stands on comes from the level.
    /// </remarks>
    private void ReadListWord(string word, int parameter)
    {
        switch (word)
        {
            case "list":
                _openList = [];
                break;
            case "listoverride":
                _openList = null;
                _openOverride = 0;
                break;
            case "listlevel" when _openList is { Count: < MaximumListLevels } levels:
                levels.Add(LabelJustification.Start);
                break;
            case "leveljc" or "leveljcn" when _openList is { Count: > 0 } levels:
                levels[^1] = parameter switch
                {
                    1 => LabelJustification.Centre,
                    2 => LabelJustification.End,
                    _ => LabelJustification.Start,
                };
                break;
            case "listid" when _openList is { } levels:
                _listLevels[parameter] = levels;
                break;
            case "listid":
                _openOverride = parameter;
                break;
            case "ls" when _openList is null:
                _listOverrides[parameter] = _openOverride;
                break;
        }
    }

    /// <summary>Which part of a paragraph's marker stands at its first line's start.</summary>
    private LabelJustification JustificationOf(int listId, int level)
        => _listOverrides.TryGetValue(listId, out int list)
           && _listLevels.TryGetValue(list, out List<LabelJustification>? levels)
           && level >= 0 && level < levels.Count
            ? levels[level]
            : LabelJustification.Start;
}
