namespace Veil.Core.Model;

/// <summary>How sure a detector is that a <see cref="Finding"/> is real sensitive data.</summary>
public enum Confidence
{
    /// <summary>Plausible match that the user should look at carefully.</summary>
    Medium,

    /// <summary>Strong match (valid format and checks passed).</summary>
    High,
}
