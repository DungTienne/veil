namespace Veil.Core.Restoration;

/// <summary>Which pending fuzzy matches the user accepted, over all the files of an analysis.</summary>
public sealed class RestoreChoices
{
    private readonly HashSet<FuzzyItemId>? _accepted;

    private RestoreChoices(bool all, HashSet<FuzzyItemId>? accepted)
    {
        IsAll = all;
        _accepted = accepted;
    }

    /// <summary>Gets the choice that takes no fuzzy match: only the exact codes are restored.</summary>
    public static RestoreChoices None { get; } = new(false, null);

    /// <summary>Gets the choice that takes every fuzzy match.</summary>
    public static RestoreChoices All { get; } = new(true, null);

    /// <summary>Gets a value indicating whether every fuzzy match is accepted.</summary>
    public bool IsAll { get; }

    /// <summary>Accepts only the given items.</summary>
    /// <param name="ids">The <see cref="PendingRestoreItem.Id"/> of each accepted item.</param>
    /// <returns>The choice.</returns>
    public static RestoreChoices Only(IEnumerable<FuzzyItemId> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return new RestoreChoices(false, [.. ids]);
    }

    /// <summary>Checks whether a pending item is accepted.</summary>
    /// <param name="id">The id of the item.</param>
    /// <returns><see langword="true"/> when it is accepted.</returns>
    public bool Accepts(FuzzyItemId id) => IsAll || (_accepted?.Contains(id) ?? false);
}
