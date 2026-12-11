namespace Veil.Core.Profiles;

/// <summary>A file in the profiles folder that could not be read as a profile.</summary>
/// <param name="FileName">The file name (no folder).</param>
/// <param name="Error"><see cref="ProfileErrorCode.Corrupted"/> or <see cref="ProfileErrorCode.NewerVersion"/>.</param>
public sealed record BrokenProfileFile(string FileName, ProfileErrorCode Error);
