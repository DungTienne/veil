namespace Veil.Core.Restoration;

/// <summary>A file in the key folder that could not be used.</summary>
/// <param name="FileName">The file name, without the folder.</param>
/// <param name="Error">Why it cannot be used.</param>
public sealed record BrokenRecoveryKeyFile(string FileName, RecoveryKeyErrorCode Error);
