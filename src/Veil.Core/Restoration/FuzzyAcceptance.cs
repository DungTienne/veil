namespace Veil.Core.Restoration;

/// <summary>
/// Which fuzzy matches of a text the user has accepted. A fuzzy match is named by the offset of its first character in the
/// text that was searched, so the same text and the same acceptance always give the same result.
/// </summary>
public readonly struct FuzzyAcceptance
{
    private readonly HashSet<int>? _starts;

    private FuzzyAcceptance(bool all, HashSet<int>? starts)
    {
        IsAll = all;
        _starts = starts;
    }

    /// <summary>Gets the acceptance that takes no fuzzy match (the default).</summary>
    public static FuzzyAcceptance None => default;

    /// <summary>Gets the acceptance that takes every fuzzy match.</summary>
    public static FuzzyAcceptance All => new(true, null);

    /// <summary>Gets a value indicating whether every fuzzy match is accepted.</summary>
    public bool IsAll { get; }

    /// <summary>Accepts the fuzzy matches that start at the given offsets of the searched text.</summary>
    /// <param name="inputStarts">The <c>InputStart</c> of each accepted pending match.</param>
    /// <returns>The acceptance.</returns>
    public static FuzzyAcceptance Only(IEnumerable<int> inputStarts)
    {
        ArgumentNullException.ThrowIfNull(inputStarts);
        return new FuzzyAcceptance(false, [.. inputStarts]);
    }

    /// <summary>Checks whether the fuzzy match that starts at an offset is accepted.</summary>
    /// <param name="inputStart">Offset of the match in the searched text.</param>
    /// <returns><see langword="true"/> when it is accepted.</returns>
    public bool Accepts(int inputStart) => IsAll || (_starts?.Contains(inputStart) ?? false);
}
