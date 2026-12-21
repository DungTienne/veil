namespace Veil.Core.Restoration;

/// <summary>
/// The part of a <c>.veilkey</c> file that is readable without the password. It is authenticated when the key is opened
/// (it is the associated data of the encryption), but it is not secret: it names no file and no value.
/// </summary>
/// <param name="FormatVersion">The version of the file layout.</param>
/// <param name="Id">The id of the key.</param>
/// <param name="CreatedAt">When the key was made, in UTC.</param>
/// <param name="CodeCount">How many pseudonyms the key holds.</param>
/// <param name="Iterations">The PBKDF2 iteration count the password key was derived with.</param>
public sealed record RecoveryKeyHeader(int FormatVersion, Guid Id, DateTimeOffset CreatedAt, int CodeCount, int Iterations);
