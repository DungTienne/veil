namespace Veil.Core.Documents.PlainText;

/// <summary>A line of a text, without its line break.</summary>
/// <param name="Index">Zero-based index of the line; equals its position in the list returned by <c>PlainTextDocument.Lines</c>.</param>
/// <param name="Start">Offset of the first character of the line in the text.</param>
/// <param name="Length">Length of the line in characters; 0 for a blank line.</param>
internal readonly record struct LineSpan(int Index, int Start, int Length);
