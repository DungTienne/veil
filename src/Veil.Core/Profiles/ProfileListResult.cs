namespace Veil.Core.Profiles;

/// <summary>The profiles found in the profiles folder.</summary>
/// <param name="Names">Names of the profiles that can be used, sorted without regard to case.</param>
/// <param name="Broken">Files that could not be read as a profile.</param>
public sealed record ProfileListResult(IReadOnlyList<string> Names, IReadOnlyList<BrokenProfileFile> Broken);
