namespace Veil.App.Services;

/// <summary>The secret store of a system that cannot protect the password (everything but Windows for now): nothing is ever saved.</summary>
public sealed class UnavailableSecretStore : ISecretStore
{
    /// <inheritdoc />
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public bool HasPassword => false;

    /// <inheritdoc />
    public Task<string?> TryGetPasswordAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);

    /// <inheritdoc />
    public Task<bool> SavePasswordAsync(string password, CancellationToken ct = default) => Task.FromResult(false);

    /// <inheritdoc />
    public Task<bool> ForgetAsync(CancellationToken ct = default) => Task.FromResult(true);
}
