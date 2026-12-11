namespace Veil.Core.Documents.PlainText;

/// <summary>Where one applied edit ended up in the new text.</summary>
/// <param name="EditIndex">Index of the edit in the list passed to <c>PlainTextDocument.Apply</c>.</param>
/// <param name="Start">Offset of the replacement in the new text.</param>
/// <param name="Length">Length of the replacement in characters.</param>
internal readonly record struct OutputSpan(int EditIndex, int Start, int Length);
