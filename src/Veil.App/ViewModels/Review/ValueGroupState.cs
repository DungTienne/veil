namespace Veil.App.ViewModels.Review;

/// <summary>What will happen to a value when the files are exported.</summary>
public enum ValueGroupState
{
    /// <summary>Every place of the value is replaced.</summary>
    Process,

    /// <summary>The value stays as it is everywhere.</summary>
    Skip,

    /// <summary>Some places of the value are replaced and some are not.</summary>
    Partial,

    /// <summary>The value is on the allowlist; it is kept as it is.</summary>
    Allowlisted,
}
