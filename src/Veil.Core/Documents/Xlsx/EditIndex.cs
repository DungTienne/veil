using System.Text;
using Veil.Core.Model;

namespace Veil.Core.Documents.Xlsx;

/// <summary>An edit whose offsets were checked against the text of its segment.</summary>
/// <param name="Start">Offset of the first replaced character.</param>
/// <param name="End">Offset after the last replaced character.</param>
/// <param name="Replacement">The new text.</param>
/// <param name="Cell">Restore only: how the cell stored its value, so that an edit of the whole cell is written back as a number or a date.</param>
internal readonly record struct ResolvedEdit(int Start, int End, string Replacement, OriginalCell? Cell = null);

/// <summary>Identifies one segment inside a sheet: the part, the cell (or range) and the index of the segment.</summary>
internal readonly record struct EditKey(XlsxPart Part, string? CellReference, int Index);

/// <summary>The edits of one segment, checked when the writer meets the segment and knows its text.</summary>
internal sealed class EditGroup
{
    private readonly List<(int Start, int Length, string Replacement, int Order, OriginalCell? Cell)> _edits = [];

    /// <summary>True once the writer found the segment and applied (or at least validated) the edits.</summary>
    public bool Consumed { get; set; }

    /// <summary>Adds an edit of the segment.</summary>
    public void Add(int start, int length, string replacement, OriginalCell? cell = null) => _edits.Add((start, length, replacement, _edits.Count, cell));

    /// <summary>Checks the edits against the text and returns them in text order.</summary>
    /// <param name="textLength">Length of the segment text.</param>
    /// <exception cref="ArgumentException">An edit lies outside the segment or two edits overlap.</exception>
    public ResolvedEdit[] Resolve(int textLength)
    {
        var resolved = new ResolvedEdit[_edits.Count];
        var ordered = new (int Start, int Length, string Replacement, int Order, OriginalCell? Cell)[_edits.Count];
        _edits.CopyTo(ordered);

        // Ties on the start keep the order in which the caller gave the edits.
        Array.Sort(ordered, static (left, right) =>
        {
            int byStart = left.Start.CompareTo(right.Start);
            return byStart != 0 ? byStart : left.Order.CompareTo(right.Order);
        });

        int previousEnd = 0;
        for (int i = 0; i < ordered.Length; i++)
        {
            (int start, int length, string replacement, _, OriginalCell? cell) = ordered[i];
            if (start < 0 || length < 0 || start > textLength - length)
            {
                throw new ArgumentException("An edit lies outside its text segment.");
            }

            if (start < previousEnd)
            {
                throw new ArgumentException("Edits must not overlap.");
            }

            resolved[i] = new ResolvedEdit(start, start + length, replacement, cell);
            previousEnd = start + length;
        }

        return resolved;
    }
}

/// <summary>The edits of one sheet, looked up by the key of the segment.</summary>
internal sealed class SheetEdits
{
    private readonly Dictionary<EditKey, EditGroup> _groups = [];

    /// <summary>All groups of the sheet.</summary>
    public IEnumerable<EditGroup> Groups => _groups.Values;

    /// <summary>Finds the edits of a segment.</summary>
    public bool TryGet(XlsxPart part, string? cellReference, int index, out EditGroup group) =>
        _groups.TryGetValue(new EditKey(part, cellReference, index), out group!);

    /// <summary>Adds an edit to the group of its segment.</summary>
    public void Add(EditKey key, TextEdit edit)
    {
        if (!_groups.TryGetValue(key, out EditGroup? group))
        {
            group = new EditGroup();
            _groups.Add(key, group);
        }

        group.Add(edit.Start, edit.Length, edit.Replacement, edit.RestoredCell);
    }
}

/// <summary>The approved edits of a workbook, grouped by sheet and segment.</summary>
internal sealed class EditIndex
{
    private readonly Dictionary<int, SheetEdits> _sheets = [];

    /// <summary>Groups the edits and checks what can be checked without reading the text.</summary>
    /// <param name="edits">The approved edits.</param>
    /// <param name="documentId">The id of the document the edits must belong to.</param>
    /// <param name="sheets">The sheets of the workbook.</param>
    /// <exception cref="ArgumentException">An edit does not point at this workbook or has impossible offsets.</exception>
    public static EditIndex Build(IReadOnlyList<TextEdit> edits, string documentId, IReadOnlyList<XlsxSheetInfo> sheets)
    {
        ArgumentNullException.ThrowIfNull(edits);

        var index = new EditIndex();
        foreach (TextEdit edit in edits)
        {
            ArgumentNullException.ThrowIfNull(edit);
            ArgumentNullException.ThrowIfNull(edit.Replacement);

            if (edit.Location is not XlsxLocation location
                || !string.Equals(location.DocumentId, documentId, StringComparison.Ordinal)
                || (uint)location.SheetIndex >= (uint)sheets.Count
                || !string.Equals(location.SheetName, sheets[location.SheetIndex].Name, StringComparison.Ordinal))
            {
                throw new ArgumentException("An edit does not point at a text segment of the workbook.", nameof(edits));
            }

            if (edit.Start < 0 || edit.Length < 0)
            {
                throw new ArgumentException("An edit lies outside its text segment.", nameof(edits));
            }

            if (!index._sheets.TryGetValue(location.SheetIndex, out SheetEdits? sheetEdits))
            {
                sheetEdits = new SheetEdits();
                index._sheets.Add(location.SheetIndex, sheetEdits);
            }

            sheetEdits.Add(new EditKey(location.Part, location.CellReference, location.Index), edit);
        }

        return index;
    }

    /// <summary>The edits of a sheet, or null when it has none.</summary>
    /// <param name="sheetIndex">Zero-based sheet index.</param>
    public SheetEdits? ForSheet(int sheetIndex) => _sheets.GetValueOrDefault(sheetIndex);

    /// <summary>Fails when an edit pointed at a segment that the writer never met.</summary>
    /// <exception cref="ArgumentException">Some edit points at no segment of the workbook.</exception>
    public void ThrowIfAnyUnconsumed()
    {
        foreach (SheetEdits sheet in _sheets.Values)
        {
            foreach (EditGroup group in sheet.Groups)
            {
                if (!group.Consumed)
                {
                    throw new ArgumentException("An edit does not point at a text segment of the workbook.");
                }
            }
        }
    }
}

/// <summary>Applies resolved edits to text.</summary>
internal static class TextEdits
{
    /// <summary>Applies the edits to a whole text.</summary>
    /// <param name="text">The original text.</param>
    /// <param name="edits">Edits in text order, as returned by <see cref="EditGroup.Resolve"/>.</param>
    public static string Apply(string text, ResolvedEdit[] edits)
    {
        if (edits.Length == 0)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        int copied = 0;
        foreach (ResolvedEdit edit in edits)
        {
            builder.Append(text, copied, edit.Start - copied);
            builder.Append(edit.Replacement);
            copied = edit.End;
        }

        return builder.Append(text, copied, text.Length - copied).ToString();
    }

    /// <summary>
    /// Applies edits to a text that is split into formatted runs. The replacement goes into the first run that the
    /// edited range touches (that run keeps its format) and the rest of the range is cut from the later runs.
    /// </summary>
    /// <param name="runs">The text of each run, in order; the segment text is their concatenation.</param>
    /// <param name="edits">Edits in text order, offsets counted over the concatenation.</param>
    /// <returns>The new text of each run.</returns>
    public static string[] ApplyToRuns(IReadOnlyList<string> runs, ResolvedEdit[] edits)
    {
        int count = runs.Count;
        var result = new string[count];
        if (count == 0)
        {
            return result;
        }

        var starts = new int[count + 1];
        for (int k = 0; k < count; k++)
        {
            starts[k + 1] = starts[k] + runs[k].Length;
        }

        var owners = new int[edits.Length];
        for (int i = 0; i < edits.Length; i++)
        {
            // The run that holds the first replaced character; an insertion at the very end goes to the last run.
            int owner = count - 1;
            for (int k = 0; k < count; k++)
            {
                if (starts[k + 1] > edits[i].Start)
                {
                    owner = k;
                    break;
                }
            }

            owners[i] = owner;
        }

        for (int k = 0; k < count; k++)
        {
            int runStart = starts[k];
            int runEnd = starts[k + 1];
            string run = runs[k];
            var builder = new StringBuilder(run.Length);
            int cursor = runStart;
            for (int i = 0; i < edits.Length; i++)
            {
                ResolvedEdit edit = edits[i];
                bool owned = owners[i] == k;
                if (!owned && (edit.End <= runStart || edit.Start >= runEnd))
                {
                    continue;
                }

                int from = Math.Max(edit.Start, runStart);
                int to = Math.Min(edit.End, runEnd);
                if (from > cursor)
                {
                    builder.Append(run, cursor - runStart, from - cursor);
                    cursor = from;
                }

                if (owned)
                {
                    builder.Append(edit.Replacement);
                }

                if (to > cursor)
                {
                    cursor = to;
                }
            }

            builder.Append(run, cursor - runStart, runEnd - cursor);
            result[k] = builder.ToString();
        }

        return result;
    }
}
