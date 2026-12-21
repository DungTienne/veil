namespace Veil.Core.Restoration;

/// <summary>Where a file is in an analysis or a restore.</summary>
public enum RestorePhase
{
    /// <summary>Waiting for its turn.</summary>
    Queued,

    /// <summary>The file is being read for codes (analysis).</summary>
    Reading,

    /// <summary>The analysis of the file finished; <see cref="RestoreProgress.Analysis"/> is set.</summary>
    Read,

    /// <summary>The restored file is being written.</summary>
    Writing,

    /// <summary>The restore of the file finished; <see cref="RestoreProgress.Result"/> is set.</summary>
    Done,
}
