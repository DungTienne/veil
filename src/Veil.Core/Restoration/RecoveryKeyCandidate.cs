namespace Veil.Core.Restoration;

/// <summary>An unlocked key the screen offers for a set of files; see <see cref="RestoreService.SuggestKeys"/>.</summary>
/// <param name="Id">The id of the key (<see cref="RecoveryKey.Id"/>).</param>
/// <param name="Lookup">The pseudonyms of the key.</param>
public sealed record RecoveryKeyCandidate(Guid Id, PseudonymLookup Lookup);
