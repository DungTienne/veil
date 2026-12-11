namespace Veil.Core.Pipeline;

/// <summary>The outcome of scanning an exported file again (F20).</summary>
public enum VerificationStatus
{
    /// <summary>The check was not done (switched off, or the file was not written).</summary>
    NotRun,

    /// <summary>Nothing sensitive was found, apart from values the user chose to keep.</summary>
    Clean,

    /// <summary>The scan found sensitive values that the user did not choose to keep.</summary>
    Remaining,
}
