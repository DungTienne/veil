namespace Veil.App.ViewModels.Rules;

/// <summary>A run of the sample text of the rule form; hits are highlighted.</summary>
/// <param name="Text">The text of the run.</param>
/// <param name="IsHit">True when the rule matches this run.</param>
public sealed record PreviewPiece(string Text, bool IsHit);
