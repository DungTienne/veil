using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Veil.App.Services;

/// <summary>
/// Keeps the recovery password in one small file of the data folder, protected with Windows DPAPI for the current Windows account
/// (<see cref="DataProtectionScope.CurrentUser"/>) and a fixed entropy of the app. Another account or machine cannot read it; the
/// file then counts as no saved password. Logs name the outcome only, never the password or the file content.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class DpapiSecretStore : ISecretStore, IDisposable
{
    /// <summary>The name of the file that holds the protected password.</summary>
    public const string FileName = "recovery-password.bin";

    // Ties the protected blob to this app: another program that uses DPAPI for the same user cannot read it by accident.
    private static readonly byte[] _entropy = "Veil.RecoveryPassword.v1"u8.ToArray();

    private readonly string _path;
    private readonly ILogger<DpapiSecretStore> _logger;

    // Operations read and write the same file; one at a time keeps them consistent.
    private readonly SemaphoreSlim _gate = new(1, 1);

    // null until the file was looked at once; then true or false until the password changes.
    private bool? _hasPassword;

    /// <summary>Initializes the store.</summary>
    /// <param name="dataFolder">The data folder of the app (it honors <c>VEIL_DATA_DIR</c>); the file goes directly inside.</param>
    /// <param name="logger">Receives outcomes only.</param>
    public DpapiSecretStore(string dataFolder, ILogger<DpapiSecretStore>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataFolder);

        _path = Path.Combine(dataFolder, FileName);
        _logger = logger ?? NullLogger<DpapiSecretStore>.Instance;
    }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public bool HasPassword
    {
        get
        {
            if (_hasPassword is { } known)
            {
                return known;
            }

            // The file is tiny and DPAPI takes microseconds; this runs once, then the answer is remembered.
            bool has = TryRead() is not null;
            _hasPassword = has;
            return has;
        }
    }

    /// <summary>Releases the lock that serializes operations.</summary>
    public void Dispose() => _gate.Dispose();

    /// <inheritdoc />
    public async Task<string?> TryGetPasswordAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            string? password = await Task.Run(TryRead, ct);
            _hasPassword = password is not null;
            return password;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<bool> SavePasswordAsync(string password, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(password);

        if (password.Length == 0)
        {
            return false;
        }

        await _gate.WaitAsync(ct);
        try
        {
            await Task.Run(() => Write(password), ct);
            _hasPassword = true;
            LogSaved();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
        {
            LogFailed("save", exception.GetType().Name);
            return false;
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> ForgetAsync(CancellationToken ct = default)
    {
        bool changed;
        await _gate.WaitAsync(ct);
        try
        {
            changed = _hasPassword != false;
            // File.Delete throws when the folder is missing, which is the normal state of a user who never saved a password.
            await Task.Run(
                () =>
                {
                    if (File.Exists(_path))
                    {
                        File.Delete(_path);
                    }
                },
                ct);
            _hasPassword = false;
            LogForgotten();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogFailed("forget", exception.GetType().Name);
            return false;
        }
        finally
        {
            _gate.Release();
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return true;
    }

    // Returns null for a missing file and for one that cannot be read (damaged, or protected for another account).
    private string? TryRead()
    {
        byte[] protectedBytes;
        try
        {
            protectedBytes = File.ReadAllBytes(_path);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogFailed("read", exception.GetType().Name);
            return null;
        }

        byte[]? plain = null;
        try
        {
            plain = ProtectedData.Unprotect(protectedBytes, _entropy, DataProtectionScope.CurrentUser);
            string password = Encoding.UTF8.GetString(plain);
            return password.Length == 0 ? null : password;
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException)
        {
            LogUnreadable();
            return null;
        }
        finally
        {
            if (plain is not null)
            {
                CryptographicOperations.ZeroMemory(plain);
            }
        }
    }

    // Writes next to the target and moves over it, so a reader never sees a half-written file.
    private void Write(string password)
    {
        byte[] plain = Encoding.UTF8.GetBytes(password);
        try
        {
            byte[] protectedBytes = ProtectedData.Protect(plain, _entropy, DataProtectionScope.CurrentUser);
            string folder = Path.GetDirectoryName(Path.GetFullPath(_path))!;
            Directory.CreateDirectory(folder);
            string temporary = Path.Combine(folder, $"~veil-{Guid.NewGuid():N}.tmp");
            try
            {
                File.WriteAllBytes(temporary, protectedBytes);
                File.Move(temporary, _path, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    // Log messages say what happened, never the password.
    [LoggerMessage(Level = LogLevel.Information, Message = "The recovery password was saved")]
    private partial void LogSaved();

    [LoggerMessage(Level = LogLevel.Information, Message = "The saved recovery password was forgotten")]
    private partial void LogForgotten();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The saved recovery password cannot be read and is treated as missing")]
    private partial void LogUnreadable();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Recovery password operation {Operation} failed ({ErrorType})")]
    private partial void LogFailed(string operation, string errorType);
}
