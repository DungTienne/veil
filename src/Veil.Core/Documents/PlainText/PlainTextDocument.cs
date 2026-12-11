using System.Text;
using Veil.Core.Model;

namespace Veil.Core.Documents.PlainText;

/// <summary>
/// Splits a text into lines and applies edits to it. Shared by <see cref="PlainTextHandler"/> and the
/// paste-text pipeline so that neither needs a stream.
/// </summary>
internal static class PlainTextDocument
{
    /// <summary>
    /// Splits a text into lines at <c>\r\n</c>, <c>\n</c> or <c>\r</c>. Blank lines are kept (so line indexes match what
    /// the user sees); an empty text and the empty remainder after a final line break produce no line.
    /// </summary>
    /// <param name="text">The text to split.</param>
    /// <returns>The lines in order; <see cref="LineSpan.Index"/> equals the position in the list.</returns>
    public static List<LineSpan> Lines(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var lines = new List<LineSpan>();
        int lineStart = 0;
        int position = 0;
        while (position < text.Length)
        {
            char ch = text[position];
            if (ch is not ('\r' or '\n'))
            {
                position++;
                continue;
            }

            lines.Add(new LineSpan(lines.Count, lineStart, position - lineStart));
            position += ch == '\r' && position + 1 < text.Length && text[position + 1] == '\n' ? 2 : 1;
            lineStart = position;
        }

        if (lineStart < text.Length)
        {
            lines.Add(new LineSpan(lines.Count, lineStart, text.Length - lineStart));
        }

        return lines;
    }

    /// <summary>Applies edits to a text. Text between lines (the original line breaks) is copied unchanged.</summary>
    /// <param name="text">The original text.</param>
    /// <param name="edits">Edits whose location is a <see cref="TextLocation"/> (line index) and whose offsets are relative to that line. Any order.</param>
    /// <param name="spans">Receives, in output order, where each replacement landed in the new text; may be null.</param>
    /// <returns>The new text.</returns>
    /// <exception cref="ArgumentException">An edit is not on a text line, lies outside its line or overlaps another edit.</exception>
    public static string Apply(string text, IReadOnlyList<TextEdit> edits, List<OutputSpan>? spans)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(edits);

        if (edits.Count == 0)
        {
            return text;
        }

        List<LineSpan> lines = Lines(text);
        var ordered = new (int EditIndex, int Start, int End)[edits.Count];
        for (int i = 0; i < edits.Count; i++)
        {
            ordered[i] = Resolve(edits[i], i, lines);
        }

        // Stable by construction: ties on Start fall back to the original index.
        Array.Sort(ordered, static (left, right) =>
        {
            int byStart = left.Start.CompareTo(right.Start);
            return byStart != 0 ? byStart : left.EditIndex.CompareTo(right.EditIndex);
        });

        var builder = new StringBuilder(text.Length);
        int copied = 0;
        foreach ((int editIndex, int start, int end) in ordered)
        {
            if (start < copied)
            {
                throw new ArgumentException("Edits must not overlap.", nameof(edits));
            }

            builder.Append(text, copied, start - copied);
            string replacement = edits[editIndex].Replacement;
            spans?.Add(new OutputSpan(editIndex, builder.Length, replacement.Length));
            builder.Append(replacement);
            copied = end;
        }

        builder.Append(text, copied, text.Length - copied);
        return builder.ToString();
    }

    private static (int EditIndex, int Start, int End) Resolve(TextEdit edit, int editIndex, List<LineSpan> lines)
    {
        ArgumentNullException.ThrowIfNull(edit);
        if (edit.Location is not TextLocation location || (uint)location.SegmentIndex >= (uint)lines.Count)
        {
            throw new ArgumentException("An edit does not point at a line of the text.", nameof(edit));
        }

        LineSpan line = lines[location.SegmentIndex];
        if (edit.Start < 0 || edit.Length < 0 || edit.Start > line.Length - edit.Length)
        {
            throw new ArgumentException("An edit lies outside its line.", nameof(edit));
        }

        ArgumentNullException.ThrowIfNull(edit.Replacement);
        int start = line.Start + edit.Start;
        return (editIndex, start, start + edit.Length);
    }
}
