namespace Veil.Core.Documents;

/// <summary>
/// Tells a writer that the file it writes is one an AI returned and that only the text of the codes is to change (plan 24,
/// decisions 12 and 15). Every step of the cleaning path that removes something is then off: Word keeps the tracked changes, the
/// embedded objects, the charts and the unused hyperlink targets; Excel keeps the stored results of formulas, the calculation
/// chain, the caches of charts and pivot tables, and the cached values of external links. Cleaning passes no mode (null), so its
/// output does not change.
/// </summary>
internal sealed class RestoreWriteMode
{
    /// <summary>A mode that keeps everything and drops no stored formula result.</summary>
    public static RestoreWriteMode Default { get; } = new();

    /// <summary>
    /// Tells whether a text holds a code of the key (an exact one or a bent one). A formula cell of a workbook whose
    /// stored result holds one is stale after the restore, so its stored result is dropped and Excel calculates it again.
    /// Null means that no stored result is dropped for that reason.
    /// </summary>
    public Func<string, bool>? HoldsCode { get; init; }
}
