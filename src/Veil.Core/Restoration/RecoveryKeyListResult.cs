namespace Veil.Core.Restoration;

/// <summary>The saved keys and the files of the key folder that could not be read.</summary>
/// <param name="Keys">The usable keys, newest first.</param>
/// <param name="Broken">The files that are not usable keys.</param>
public sealed record RecoveryKeyListResult(IReadOnlyList<RecoveryKeyInfo> Keys, IReadOnlyList<BrokenRecoveryKeyFile> Broken);
