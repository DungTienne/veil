namespace Veil.Core.Model;

/// <summary>The category of sensitive data a <see cref="Finding"/> represents.</summary>
public enum FindingKind
{
    /// <summary>Vietnamese phone number.</summary>
    Phone,

    /// <summary>Email address.</summary>
    Email,

    /// <summary>12-digit citizen identity number (CCCD).</summary>
    CitizenId,

    /// <summary>9-digit legacy identity number (CMND).</summary>
    LegacyId,

    /// <summary>Data matched by a user-defined rule.</summary>
    Custom,
}
