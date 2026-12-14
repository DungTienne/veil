namespace Veil.Core.Profiles;

/// <summary>
/// A source file that was cleaned recently. Holds only where the file is and when it was cleaned, never any of
/// its content or detected values.
/// </summary>
/// <param name="Path">Full path of the source (original) file.</param>
/// <param name="CleanedAt">When the file was exported.</param>
public sealed record RecentFile(string Path, DateTimeOffset CleanedAt);
