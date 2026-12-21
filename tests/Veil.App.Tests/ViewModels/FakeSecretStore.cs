using Veil.App.Services;

namespace Veil.App.Tests.ViewModels;

/// <summary>Hand-written secret store fake: holds the password in memory and can be told to fail.</summary>
internal sealed class FakeSecretStore : ISecretStore
{
    /// <summary>Gets or sets the saved password; null means none is saved.</summary>
    public string? Password { get; set; }

    /// <summary>Gets or sets a value indicating whether saving fails (the old password stays).</summary>
    public bool FailsToSave { get; set; }

    /// <summary>Gets or sets a value indicating whether forgetting fails (the password stays).</summary>
    public bool FailsToForget { get; set; }

    /// <summary>Gets how many times a password was saved.</summary>
    public int SaveCount { get; private set; }

    /// <summary>Gets how many times the password was forgotten.</summary>
    public int ForgetCount { get; private set; }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public bool HasPassword => Password is not null;

    /// <summary>Raises <see cref="Changed"/> as if another screen had set or forgotten the password.</summary>
    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    /// <inheritdoc />
    public Task<string?> TryGetPasswordAsync(CancellationToken ct = default) => Task.FromResult(Password);

    /// <inheritdoc />
    public Task<bool> SavePasswordAsync(string password, CancellationToken ct = default)
    {
        if (FailsToSave || password.Length == 0)
        {
            return Task.FromResult(false);
        }

        Password = password;
        SaveCount++;
        RaiseChanged();
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public Task<bool> ForgetAsync(CancellationToken ct = default)
    {
        if (FailsToForget)
        {
            return Task.FromResult(false);
        }

        Password = null;
        ForgetCount++;
        RaiseChanged();
        return Task.FromResult(true);
    }
}
