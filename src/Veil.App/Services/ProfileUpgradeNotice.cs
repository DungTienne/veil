namespace Veil.App.Services;

/// <summary>Tells that a profile written by an older version of the app got built-in kinds it did not have (switched on by default).</summary>
/// <param name="ProfileName">The name of the profile that was upgraded.</param>
/// <param name="AddedKinds">How many built-in kinds were added.</param>
public sealed record ProfileUpgradeNotice(string ProfileName, int AddedKinds);
