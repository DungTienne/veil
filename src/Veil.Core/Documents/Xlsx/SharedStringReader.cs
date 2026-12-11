using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Veil.Core.Documents.Xlsx;

/// <summary>The shared string table of a workbook, loaded into memory once and indexed by the cell value.</summary>
internal sealed class SharedStringReader
{
    private readonly List<string> _texts;
    private readonly HashSet<int> _richIndexes;

    private SharedStringReader(List<string> texts, HashSet<int> richIndexes)
    {
        _texts = texts;
        _richIndexes = richIndexes;
    }

    /// <summary>Number of items, counting empty and unused ones (indexes must stay stable).</summary>
    public int Count => _texts.Count;

    /// <summary>Reads the table of the workbook, streaming one <c>si</c> item at a time. A workbook without one gives an empty table.</summary>
    public static SharedStringReader Load(WorkbookPart workbookPart)
    {
        ArgumentNullException.ThrowIfNull(workbookPart);

        var texts = new List<string>();
        var richIndexes = new HashSet<int>();
        if (workbookPart.SharedStringTablePart is { } tablePart)
        {
            using OpenXmlReader reader = OpenXmlReader.Create(tablePart);
            while (reader.Read())
            {
                if (reader.IsStartElement && reader.ElementType == typeof(SharedStringItem))
                {
                    var item = (SharedStringItem)reader.LoadCurrentElement()!;
                    string text = RichText.Read(item, out bool hasRuns);
                    if (hasRuns)
                    {
                        richIndexes.Add(texts.Count);
                    }

                    texts.Add(text);
                }
            }
        }

        return new SharedStringReader(texts, richIndexes);
    }

    /// <summary>Gets the text of an item.</summary>
    /// <param name="index">Zero-based index stored in the cell.</param>
    /// <param name="text">The text, or null when the index is out of range.</param>
    public bool TryGetText(int index, out string text)
    {
        if ((uint)index < (uint)_texts.Count)
        {
            text = _texts[index];
            return true;
        }

        text = string.Empty;
        return false;
    }

    /// <summary>True when the item is made of formatted runs (text is the concatenation of the runs).</summary>
    /// <param name="index">Zero-based index stored in the cell.</param>
    public bool IsRich(int index) => _richIndexes.Contains(index);
}
