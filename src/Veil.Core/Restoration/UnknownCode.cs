namespace Veil.Core.Restoration;

/// <summary>A code of the shape <c>[LABEL_n]</c> whose label is known but whose number is not in the lookup. It is left as it is.</summary>
/// <param name="InputStart">Offset of the code in the text that was searched.</param>
/// <param name="Text">The code as written.</param>
public readonly record struct UnknownCode(int InputStart, string Text);
