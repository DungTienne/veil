namespace Veil.Core.Restoration;

/// <summary>What the list of saved keys shows about one key; read from the header, so no password is needed.</summary>
/// <param name="Id">The id of the key.</param>
/// <param name="CreatedAt">When the key was made, in UTC.</param>
/// <param name="CodeCount">How many pseudonyms the key holds.</param>
public sealed record RecoveryKeyInfo(Guid Id, DateTimeOffset CreatedAt, int CodeCount);
