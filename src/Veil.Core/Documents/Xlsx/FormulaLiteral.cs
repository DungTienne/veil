namespace Veil.Core.Documents.Xlsx;

/// <summary>A string literal found inside a cell formula.</summary>
/// <param name="Start">Offset in the formula of the first character after the opening quote.</param>
/// <param name="Length">Number of characters between the quotes in the formula, escaped quotes (<c>""</c>) counting as two.</param>
/// <param name="Text">The literal as the user sees it: <c>""</c> unescaped to <c>"</c>.</param>
internal readonly record struct FormulaLiteral(int Start, int Length, string Text);
