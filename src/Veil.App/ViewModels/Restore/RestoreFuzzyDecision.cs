namespace Veil.App.ViewModels.Restore;

/// <summary>What the user decided for a code the AI bent.</summary>
public enum RestoreFuzzyDecision
{
    /// <summary>Not decided yet; counts as skipped when the files are restored.</summary>
    Pending,

    /// <summary>The code is replaced by the original value.</summary>
    Accepted,

    /// <summary>The code stays as the AI wrote it.</summary>
    Skipped,
}
