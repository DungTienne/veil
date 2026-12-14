namespace Veil.App.ViewModels.Export;

/// <summary>What the check of a new file found, for the colour of the result.</summary>
public enum RowVerificationKind
{
    /// <summary>No result: the file is not finished.</summary>
    None,

    /// <summary>The check found nothing left (values the user left on purpose do not count).</summary>
    Clean,

    /// <summary>The check found values that were not replaced.</summary>
    Remaining,

    /// <summary>The check was switched off.</summary>
    NotRun,

    /// <summary>There is no new file to check (it failed, was cancelled or skipped).</summary>
    Failed,
}
