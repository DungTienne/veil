using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Veil.Core.Profiles;

namespace Veil.Core.Restoration;

/// <summary>
/// Keeps recovery keys as one <c>&lt;id&gt;.veilkey</c> file each in the <c>keys</c> folder of the data folder (plan 24, ADR-019).
/// The files are encrypted (<see cref="RecoveryKeyCipher"/>); listing needs no password because it reads the headers only.
/// Every write is atomic, and an import or an export never replaces a file. Expected failures are returned as
/// <see cref="RecoveryKeyErrorCode"/>; the store logs key ids, counts and codes, never values, file names of the sources or passwords.
/// </summary>
public sealed partial class RecoveryKeyStore : IDisposable
{
    private const string FolderName = "keys";
    private const string FileExtension = ".veilkey";

    private readonly string _folder;
    private readonly ILogger<RecoveryKeyStore> _logger;

    // Operations read the folder and then write; one at a time keeps the check and the write consistent.
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Creates a store for the keys folder of a data folder.</summary>
    /// <param name="dataDirectory">The data folder of the app; the keys go to its <c>keys</c> subfolder (created when first written to).</param>
    /// <param name="logger">Optional logger; only key ids, counts and error codes are logged.</param>
    public RecoveryKeyStore(string dataDirectory, ILogger<RecoveryKeyStore>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);

        _folder = Path.Combine(dataDirectory, FolderName);
        _logger = logger ?? NullLogger<RecoveryKeyStore>.Instance;
    }

    /// <summary>The folder that holds the key files.</summary>
    public string Folder => _folder;

    // Lets the tests derive keys with few iterations; the app always uses the default.
    internal int Iterations { get; init; } = RecoveryKeyCipher.DefaultIterations;

    /// <summary>Releases the lock that serializes operations.</summary>
    public void Dispose() => _gate.Dispose();

    /// <summary>Lists the usable keys and the files that could not be read. Never throws for a broken file.</summary>
    /// <param name="cancellationToken">Cancels the listing.</param>
    public async Task<RecoveryKeyListResult> ListAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            List<Entry> entries = await ReadEntriesAsync(cancellationToken).ConfigureAwait(false);
            var keys = entries
                .Where(static entry => entry.Header is not null)
                .Select(static entry => new RecoveryKeyInfo(entry.Header!.Id, entry.Header.CreatedAt, entry.Header.CodeCount))
                .OrderByDescending(static info => info.CreatedAt)
                .ToList();
            var broken = entries
                .Where(static entry => entry.Error is not null)
                .Select(static entry => new BrokenRecoveryKeyFile(Path.GetFileName(entry.Path), entry.Error!.Value))
                .ToList();
            return new RecoveryKeyListResult(keys, broken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Encrypts a key with a password and saves it as <c>&lt;id&gt;.veilkey</c> (atomic; a file of the same key is replaced).</summary>
    /// <param name="key">The key to save.</param>
    /// <param name="password">The password; empty gives <see cref="RecoveryKeyErrorCode.InvalidPassword"/>.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<RecoveryKeyOperationResult> SaveAsync(RecoveryKey key, string password, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(password);

        if (password.Length == 0)
        {
            return RecoveryKeyOperationResult.Failure(RecoveryKeyErrorCode.InvalidPassword);
        }

        // Deriving the key takes a fraction of a second of CPU; keep it off the calling (UI) thread.
        int iterations = Iterations;
        byte[] content = await Task.Run(() => RecoveryKeyCipher.Encrypt(key, password, iterations), cancellationToken).ConfigureAwait(false);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            string path = Path.Combine(_folder, key.Id.ToString("D") + FileExtension);
            await AtomicFile.WriteAllBytesAsync(path, content, cancellationToken).ConfigureAwait(false);
            LogSaved(key.Id, key.Entries.Count);
            return RecoveryKeyOperationResult.Success(key.Id);
        }
        catch (Exception exception) when (IsIoFailure(exception))
        {
            LogFailed("save", RecoveryKeyErrorCode.IoError);
            return RecoveryKeyOperationResult.Failure(RecoveryKeyErrorCode.IoError, key.Id);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Opens a saved key with its password.</summary>
    /// <param name="id">The id of the key.</param>
    /// <param name="password">The password the key was saved with.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The key, or <see cref="RecoveryKeyErrorCode.NotFound"/>, <see cref="RecoveryKeyErrorCode.InvalidPassword"/>,
    /// <see cref="RecoveryKeyErrorCode.WrongPassword"/>, <see cref="RecoveryKeyErrorCode.Corrupted"/>, <see cref="RecoveryKeyErrorCode.NewerVersion"/>
    /// or <see cref="RecoveryKeyErrorCode.IoError"/>.</returns>
    public async Task<RecoveryKeyOpenResult> OpenAsync(Guid id, string password, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(password);

        byte[] content;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Entry? entry = FindEntry(await ReadEntriesAsync(cancellationToken).ConfigureAwait(false), id);
            if (entry is null)
            {
                return RecoveryKeyOpenResult.Failure(RecoveryKeyErrorCode.NotFound);
            }

            content = await File.ReadAllBytesAsync(entry.Path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsIoFailure(exception))
        {
            LogFailed("open", RecoveryKeyErrorCode.IoError);
            return RecoveryKeyOpenResult.Failure(RecoveryKeyErrorCode.IoError);
        }
        finally
        {
            _gate.Release();
        }

        RecoveryKeyOpenResult result = await Task.Run(() => RecoveryKeyCipher.Decrypt(content, password), cancellationToken).ConfigureAwait(false);
        if (result.Error is { } error)
        {
            LogOpenFailed(id, error);
        }

        return result;
    }

    /// <summary>
    /// Copies a <c>.veilkey</c> file into the store (for example one made on another machine). The file is only read, and it is
    /// checked as far as that is possible without its password. A key whose id is already in the store is not copied.
    /// </summary>
    /// <param name="path">The key file to import.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The id of the key, or <see cref="RecoveryKeyErrorCode.NotFound"/>, <see cref="RecoveryKeyErrorCode.Corrupted"/>,
    /// <see cref="RecoveryKeyErrorCode.NewerVersion"/>, <see cref="RecoveryKeyErrorCode.AlreadyExists"/> (the id is set) or <see cref="RecoveryKeyErrorCode.IoError"/>.</returns>
    public async Task<RecoveryKeyOperationResult> ImportAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        byte[] content;
        try
        {
            content = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return RecoveryKeyOperationResult.Failure(RecoveryKeyErrorCode.NotFound);
        }
        catch (Exception exception) when (IsIoFailure(exception))
        {
            LogFailed("import", RecoveryKeyErrorCode.IoError);
            return RecoveryKeyOperationResult.Failure(RecoveryKeyErrorCode.IoError);
        }

        RecoveryKeyErrorCode? readError = Validate(content, out RecoveryKeyHeader? header);
        if (readError is { } rejected)
        {
            LogFailed("import", rejected);
            return RecoveryKeyOperationResult.Failure(rejected);
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (FindEntry(await ReadEntriesAsync(cancellationToken).ConfigureAwait(false), header!.Id) is not null)
            {
                LogFailed("import", RecoveryKeyErrorCode.AlreadyExists);
                return RecoveryKeyOperationResult.Failure(RecoveryKeyErrorCode.AlreadyExists, header.Id);
            }

            string target = Path.Combine(_folder, header.Id.ToString("D") + FileExtension);
            await AtomicFile.WriteAllBytesAsync(target, content, cancellationToken, overwrite: false).ConfigureAwait(false);
            LogImported(header.Id, header.CodeCount);
            return RecoveryKeyOperationResult.Success(header.Id);
        }
        catch (Exception exception) when (IsIoFailure(exception))
        {
            // A file with that name that is not a usable key (so it was not found above) is never replaced.
            LogFailed("import", RecoveryKeyErrorCode.IoError);
            return RecoveryKeyOperationResult.Failure(RecoveryKeyErrorCode.IoError, header!.Id);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Copies a saved key to a file of the user's choice (for example to take it to another machine). Never replaces a file.</summary>
    /// <param name="id">The id of the key.</param>
    /// <param name="destinationPath">Where to write the copy; the folder is created when missing.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The id of the key, or <see cref="RecoveryKeyErrorCode.NotFound"/>, <see cref="RecoveryKeyErrorCode.DestinationExists"/>
    /// or <see cref="RecoveryKeyErrorCode.IoError"/>.</returns>
    public async Task<RecoveryKeyOperationResult> ExportAsync(Guid id, string destinationPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        byte[] content;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Entry? entry = FindEntry(await ReadEntriesAsync(cancellationToken).ConfigureAwait(false), id);
            if (entry is null)
            {
                return RecoveryKeyOperationResult.Failure(RecoveryKeyErrorCode.NotFound, id);
            }

            content = await File.ReadAllBytesAsync(entry.Path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsIoFailure(exception))
        {
            LogFailed("export", RecoveryKeyErrorCode.IoError);
            return RecoveryKeyOperationResult.Failure(RecoveryKeyErrorCode.IoError, id);
        }
        finally
        {
            _gate.Release();
        }

        try
        {
            if (File.Exists(destinationPath))
            {
                LogFailed("export", RecoveryKeyErrorCode.DestinationExists);
                return RecoveryKeyOperationResult.Failure(RecoveryKeyErrorCode.DestinationExists, id);
            }

            await AtomicFile.WriteAllBytesAsync(destinationPath, content, cancellationToken, overwrite: false).ConfigureAwait(false);
            LogExported(id);
            return RecoveryKeyOperationResult.Success(id);
        }
        catch (Exception exception) when (IsIoFailure(exception))
        {
            // The file may have appeared since the check above.
            RecoveryKeyErrorCode code = File.Exists(destinationPath) ? RecoveryKeyErrorCode.DestinationExists : RecoveryKeyErrorCode.IoError;
            LogFailed("export", code);
            return RecoveryKeyOperationResult.Failure(code, id);
        }
    }

    /// <summary>Deletes a saved key. Without the key, the files that were made with it can no longer be restored.</summary>
    /// <param name="id">The id of the key.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<RecoveryKeyOperationResult> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Entry? entry = FindEntry(await ReadEntriesAsync(cancellationToken).ConfigureAwait(false), id);
            if (entry is null)
            {
                return RecoveryKeyOperationResult.Failure(RecoveryKeyErrorCode.NotFound, id);
            }

            File.Delete(entry.Path);
            LogDeleted(id);
            return RecoveryKeyOperationResult.Success(id);
        }
        catch (Exception exception) when (IsIoFailure(exception))
        {
            LogFailed("delete", RecoveryKeyErrorCode.IoError);
            return RecoveryKeyOperationResult.Failure(RecoveryKeyErrorCode.IoError, id);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static bool IsIoFailure(Exception exception) => exception is IOException or UnauthorizedAccessException;

    // What can be checked without the password: the header, and room for the tag.
    private static RecoveryKeyErrorCode? Validate(byte[] content, out RecoveryKeyHeader? header)
    {
        RecoveryKeyErrorCode? error = RecoveryKeyCipher.TryReadHeader(content, out header);
        if (error is null && content.Length < RecoveryKeyCipher.HeaderSize + 16)
        {
            header = null;
            return RecoveryKeyErrorCode.Corrupted;
        }

        return error;
    }

    private static Entry? FindEntry(List<Entry> entries, Guid id) => entries.Find(entry => entry.Header?.Id == id);

    private async Task<List<Entry>> ReadEntriesAsync(CancellationToken cancellationToken)
    {
        var entries = new List<Entry>();
        if (!Directory.Exists(_folder))
        {
            return entries;
        }

        var seen = new HashSet<Guid>();
        IOrderedEnumerable<string> paths = Directory.EnumerateFiles(_folder, "*" + FileExtension)
            .Where(static path => string.Equals(Path.GetExtension(path), FileExtension, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase);

        foreach (string path in paths)
        {
            (RecoveryKeyHeader? header, RecoveryKeyErrorCode? error) = await ReadHeaderAsync(path, cancellationToken).ConfigureAwait(false);
            if (error is { } code)
            {
                LogFileUnusable(Path.GetFileName(path), code);
                entries.Add(new Entry(path, null, code));
            }
            else if (seen.Add(header!.Id))
            {
                entries.Add(new Entry(path, header, null));
            }
            else
            {
                // Two files hold the same key (for example a copied file); the first one wins.
                LogDuplicateKey(Path.GetFileName(path));
            }
        }

        return entries;
    }

    // Reads the header only: the files can be large and listing must stay fast.
    private static async Task<(RecoveryKeyHeader? Header, RecoveryKeyErrorCode? Error)> ReadHeaderAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1, useAsync: true);
            await using (stream.ConfigureAwait(false))
            {
                var buffer = new byte[RecoveryKeyCipher.HeaderSize];
                int read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                if (stream.Length < RecoveryKeyCipher.HeaderSize + 16)
                {
                    return (null, RecoveryKeyErrorCode.Corrupted);
                }

                RecoveryKeyErrorCode? error = RecoveryKeyCipher.TryReadHeader(buffer.AsSpan(0, read), out RecoveryKeyHeader? header);
                return (header, error);
            }
        }
        catch (Exception exception) when (IsIoFailure(exception))
        {
            return (null, RecoveryKeyErrorCode.IoError);
        }
    }

    // Log messages carry key ids, counts and error codes only, never values, source file names or passwords.
    [LoggerMessage(Level = LogLevel.Information, Message = "Saved recovery key {KeyId} with {CodeCount} codes")]
    private partial void LogSaved(Guid keyId, int codeCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Imported recovery key {KeyId} with {CodeCount} codes")]
    private partial void LogImported(Guid keyId, int codeCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Exported recovery key {KeyId}")]
    private partial void LogExported(Guid keyId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted recovery key {KeyId}")]
    private partial void LogDeleted(Guid keyId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Recovery key operation {Operation} failed ({Error})")]
    private partial void LogFailed(string operation, RecoveryKeyErrorCode error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Recovery key {KeyId} could not be opened ({Error})")]
    private partial void LogOpenFailed(Guid keyId, RecoveryKeyErrorCode error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Key file {FileName} cannot be used ({Error})")]
    private partial void LogFileUnusable(string fileName, RecoveryKeyErrorCode error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Key file {FileName} repeats the id of another key file and is ignored")]
    private partial void LogDuplicateKey(string fileName);

    private sealed record Entry(string Path, RecoveryKeyHeader? Header, RecoveryKeyErrorCode? Error);
}
