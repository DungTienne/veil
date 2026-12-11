namespace Veil.Core.Profiles;

/// <summary>Expected reasons a profile operation fails (reported as results, not as exceptions).</summary>
public enum ProfileErrorCode
{
    /// <summary>The file is not valid profile JSON.</summary>
    Corrupted,

    /// <summary>The file was written by a newer version of the app.</summary>
    NewerVersion,

    /// <summary>No profile (or file) with that name exists.</summary>
    NotFound,

    /// <summary>Another profile already uses that name.</summary>
    NameTaken,

    /// <summary>The name is empty or blank.</summary>
    InvalidName,
}
