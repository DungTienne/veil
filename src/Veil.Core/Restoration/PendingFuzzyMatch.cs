using Veil.Core.Model;

namespace Veil.Core.Restoration;

/// <summary>
/// A code the AI bent that waits for the user: restore it or leave it. The value it would become is not part of this type;
/// get it with <see cref="PseudonymLookup.TryGetEntry"/> and <see cref="Pseudonym"/>.
/// </summary>
/// <param name="InputStart">Offset of the code in the text that was searched; it names this match in <see cref="FuzzyAcceptance.Only"/>.</param>
/// <param name="InputLength">Length of the code as written.</param>
/// <param name="MatchedText">The code as written, for example <c>SDT 001</c>.</param>
/// <param name="Pseudonym">The pseudonym it stands for, with brackets.</param>
/// <param name="Context">The text around the code, at most 40 characters on each side.</param>
public sealed record PendingFuzzyMatch(int InputStart, int InputLength, string MatchedText, string Pseudonym, FindingContext Context);
