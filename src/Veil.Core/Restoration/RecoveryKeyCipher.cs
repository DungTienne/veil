using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Veil.Core.Restoration;

/// <summary>
/// Turns a <see cref="RecoveryKey"/> into the bytes of a <c>.veilkey</c> file and back (plan 24, ADR-019). The file is
/// AES-256-GCM encrypted with a key derived from the password by PBKDF2-SHA256 (random salt, iteration count stored in the
/// file so it can be raised later).
/// </summary>
/// <remarks>
/// <para>
/// Layout (integers little-endian): an 8-byte magic <c>VEILKEY\0</c>, the format version (2 bytes), the key id (16 bytes,
/// RFC 4122 order), the creation time as UTC ticks (8), the number of codes (4), the KDF id (1, always 1 = PBKDF2-SHA256),
/// the iteration count (4), the salt (16) and the GCM nonce (12): 71 bytes of header in all. Then the ciphertext of the JSON
/// payload (source file names and entries) and the 16-byte GCM tag. The whole header is the associated data of the
/// encryption, so changing any byte of it, or of the ciphertext, makes the key impossible to open.
/// </para>
/// <para>Nothing here logs or prints a value or a password. Buffers that held the password or the derived key are zeroed after use.</para>
/// </remarks>
public static class RecoveryKeyCipher
{
    /// <summary>The PBKDF2 iteration count used for new keys (OWASP guidance for PBKDF2-HMAC-SHA256).</summary>
    public const int DefaultIterations = 600_000;

    /// <summary>The size in bytes of the part of the file that is readable without the password.</summary>
    public const int HeaderSize = 71;

    internal const int CurrentFormatVersion = 1;

    // An imported file decides how long deriving the key takes, so the count it asks for is limited.
    internal const int MaxIterations = 10_000_000;

    private const int KdfPbkdf2Sha256 = 1;
    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int KeySize = 32;

    private const int VersionOffset = 8;
    private const int IdOffset = 10;
    private const int CreatedAtOffset = 26;
    private const int CodeCountOffset = 34;
    private const int KdfOffset = 38;
    private const int IterationsOffset = 39;
    private const int SaltOffset = 43;
    private const int NonceOffset = 59;

    private static readonly byte[] _magic = [(byte)'V', (byte)'E', (byte)'I', (byte)'L', (byte)'K', (byte)'E', (byte)'Y', 0];

    /// <summary>Encrypts a key with a password.</summary>
    /// <param name="key">The key to protect.</param>
    /// <param name="password">The password; must not be empty.</param>
    /// <returns>The bytes of the <c>.veilkey</c> file.</returns>
    /// <exception cref="ArgumentException">The password is empty.</exception>
    public static byte[] Encrypt(RecoveryKey key, string password) => Encrypt(key, password, DefaultIterations);

    /// <summary>Reads the part of a <c>.veilkey</c> file that needs no password.</summary>
    /// <param name="content">The start of the file; at least <see cref="HeaderSize"/> bytes.</param>
    /// <param name="header">The header when it could be read.</param>
    /// <returns><see langword="null"/> on success, otherwise <see cref="RecoveryKeyErrorCode.Corrupted"/> or <see cref="RecoveryKeyErrorCode.NewerVersion"/>.</returns>
    public static RecoveryKeyErrorCode? TryReadHeader(ReadOnlySpan<byte> content, out RecoveryKeyHeader? header)
    {
        header = null;
        if (content.Length < HeaderSize || !content[.._magic.Length].SequenceEqual(_magic))
        {
            return RecoveryKeyErrorCode.Corrupted;
        }

        int version = BinaryPrimitives.ReadUInt16LittleEndian(content[VersionOffset..]);
        if (version > CurrentFormatVersion)
        {
            return RecoveryKeyErrorCode.NewerVersion;
        }

        long ticks = BinaryPrimitives.ReadInt64LittleEndian(content[CreatedAtOffset..]);
        int codeCount = BinaryPrimitives.ReadInt32LittleEndian(content[CodeCountOffset..]);
        int iterations = BinaryPrimitives.ReadInt32LittleEndian(content[IterationsOffset..]);
        if (version < 1
            || content[KdfOffset] != KdfPbkdf2Sha256
            || ticks < 0 || ticks > DateTime.MaxValue.Ticks
            || codeCount < 0
            || iterations is < 1 or > MaxIterations)
        {
            return RecoveryKeyErrorCode.Corrupted;
        }

        var id = new Guid(content.Slice(IdOffset, 16), bigEndian: true);
        header = new RecoveryKeyHeader(version, id, new DateTimeOffset(ticks, TimeSpan.Zero), codeCount, iterations);
        return null;
    }

    /// <summary>Decrypts a <c>.veilkey</c> file.</summary>
    /// <param name="content">The whole file.</param>
    /// <param name="password">The password the key was protected with.</param>
    /// <returns>
    /// The key, or <see cref="RecoveryKeyErrorCode.InvalidPassword"/> (empty password), <see cref="RecoveryKeyErrorCode.Corrupted"/>,
    /// <see cref="RecoveryKeyErrorCode.NewerVersion"/> or <see cref="RecoveryKeyErrorCode.WrongPassword"/> (which also covers a changed file).
    /// Never throws for a bad file or a bad password.
    /// </returns>
    public static RecoveryKeyOpenResult Decrypt(byte[] content, string password)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(password);

        if (TryReadHeader(content, out RecoveryKeyHeader? header) is { } headerError)
        {
            return RecoveryKeyOpenResult.Failure(headerError);
        }

        if (password.Length == 0)
        {
            return RecoveryKeyOpenResult.Failure(RecoveryKeyErrorCode.InvalidPassword);
        }

        if (content.Length < HeaderSize + TagSize)
        {
            return RecoveryKeyOpenResult.Failure(RecoveryKeyErrorCode.Corrupted);
        }

        int cipherLength = content.Length - HeaderSize - TagSize;
        var plaintext = new byte[cipherLength];
        byte[] aesKey = DeriveKey(password, content.AsSpan(SaltOffset, SaltSize), header!.Iterations);
        try
        {
            using var aes = new AesGcm(aesKey, TagSize);
            aes.Decrypt(
                content.AsSpan(NonceOffset, NonceSize),
                content.AsSpan(HeaderSize, cipherLength),
                content.AsSpan(HeaderSize + cipherLength, TagSize),
                plaintext,
                content.AsSpan(0, HeaderSize));
            return ReadPayload(header, plaintext);
        }
        catch (CryptographicException)
        {
            return RecoveryKeyOpenResult.Failure(RecoveryKeyErrorCode.WrongPassword);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(aesKey);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    // The iteration count is a parameter so that tests do not spend a second per key; callers outside the tests use the default.
    internal static byte[] Encrypt(RecoveryKey key, string password, int iterations)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentException.ThrowIfNullOrEmpty(password);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(iterations, MaxIterations);

        var payload = new RecoveryKeyPayload([.. key.SourceFileNames], new Dictionary<string, RecoveryEntry>(key.Entries));
        byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(payload, RecoveryKeyJsonContext.Default.RecoveryKeyPayload);
        byte[] aesKey = [];
        try
        {
            var output = new byte[HeaderSize + plaintext.Length + TagSize];
            WriteHeader(output, key, iterations);
            aesKey = DeriveKey(password, output.AsSpan(SaltOffset, SaltSize), iterations);

            using var aes = new AesGcm(aesKey, TagSize);
            aes.Encrypt(
                output.AsSpan(NonceOffset, NonceSize),
                plaintext,
                output.AsSpan(HeaderSize, plaintext.Length),
                output.AsSpan(HeaderSize + plaintext.Length, TagSize),
                output.AsSpan(0, HeaderSize));
            return output;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(aesKey);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static void WriteHeader(byte[] output, RecoveryKey key, int iterations)
    {
        Span<byte> header = output.AsSpan(0, HeaderSize);
        _magic.CopyTo(header);
        BinaryPrimitives.WriteUInt16LittleEndian(header[VersionOffset..], CurrentFormatVersion);
        key.Id.TryWriteBytes(header.Slice(IdOffset, 16), bigEndian: true, out _);
        BinaryPrimitives.WriteInt64LittleEndian(header[CreatedAtOffset..], key.CreatedAt.UtcTicks);
        BinaryPrimitives.WriteInt32LittleEndian(header[CodeCountOffset..], key.Entries.Count);
        header[KdfOffset] = KdfPbkdf2Sha256;
        BinaryPrimitives.WriteInt32LittleEndian(header[IterationsOffset..], iterations);
        RandomNumberGenerator.Fill(header.Slice(SaltOffset, SaltSize));
        RandomNumberGenerator.Fill(header.Slice(NonceOffset, NonceSize));
    }

    private static byte[] DeriveKey(string password, ReadOnlySpan<byte> salt, int iterations)
    {
        byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
        try
        {
            return Rfc2898DeriveBytes.Pbkdf2(passwordBytes, salt, iterations, HashAlgorithmName.SHA256, KeySize);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
        }
    }

    // The plaintext is authenticated, so a bad shape here means a file written by something else with the right password.
    private static RecoveryKeyOpenResult ReadPayload(RecoveryKeyHeader header, byte[] plaintext)
    {
        RecoveryKeyPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize(plaintext, RecoveryKeyJsonContext.Default.RecoveryKeyPayload);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return RecoveryKeyOpenResult.Failure(RecoveryKeyErrorCode.Corrupted);
        }

        // System.Text.Json does not enforce non-nullable members, so check what the rest of the app relies on.
        if (payload?.SourceFileNames is null
            || payload.Entries is null
            || payload.Entries.Count != header.CodeCount
            || payload.SourceFileNames.Any(static name => name is null)
            || payload.Entries.Any(static pair => pair.Value?.Original is null || (pair.Value.Cell is { } cell && cell.RawValue is null)))
        {
            return RecoveryKeyOpenResult.Failure(RecoveryKeyErrorCode.Corrupted);
        }

        return RecoveryKeyOpenResult.Success(new RecoveryKey(header.Id, header.CreatedAt, payload.SourceFileNames, payload.Entries));
    }
}
