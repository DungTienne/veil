using Veil.Core.Model;

namespace Veil.Core.Restoration;

/// <summary>A code of the shape <c>[LABEL_n]</c> whose label is known but whose number is not in the key. It is left as it is.</summary>
/// <param name="Location">Where the code stands in the file.</param>
/// <param name="InputStart">Offset of the code in the text of its segment.</param>
/// <param name="Text">The code as written.</param>
public readonly record struct LocatedUnknownCode(Location Location, int InputStart, string Text);
