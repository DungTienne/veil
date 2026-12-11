using Veil.Core.Model;

namespace Veil.App.ViewModels;

/// <summary>A run of the cleaned text: either text kept as it was or a replacement.</summary>
/// <param name="Text">The characters of this run.</param>
/// <param name="IsReplacement">True when the run was put in place of sensitive data (it is highlighted).</param>
/// <param name="Kind">Kind of data that was replaced; null for kept text.</param>
public sealed record OutputPiece(string Text, bool IsReplacement, FindingKind? Kind = null);
