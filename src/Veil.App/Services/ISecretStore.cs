namespace Veil.App.Services;

/// <summary>
/// Keeps the password of the recovery keys on this machine so the user does not type it again (plan 24, ADR-019). The password is
/// protected for the current user of the operating system; it is never written in plain form, never logged and never part of a
/// <c>ToString</c>. A saved password that cannot be read (damaged, or made by another user) counts as no saved password.
/// </summary>
public interface ISecretStore
{
    /// <summary>Occurs after the saved password was set, changed or forgotten. Raised on the context of the caller of the operation.</summary>
    event EventHandler? Changed;

    /// <summary>Gets a value indicating whether a password is saved and can be read. Cheap (a small file); the answer is remembered until the password changes.</summary>
    bool HasPassword { get; }

    /// <summary>Reads the saved password.</summary>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The password, or null when none is saved or it cannot be read.</returns>
    Task<string?> TryGetPasswordAsync(CancellationToken ct = default);

    /// <summary>Saves a password, replacing the one that was saved.</summary>
    /// <param name="password">The password; empty is refused.</param>
    /// <param name="ct">Cancels the save.</param>
    /// <returns>True when the password was saved; false when it was empty or the save failed (the old password stays).</returns>
    Task<bool> SavePasswordAsync(string password, CancellationToken ct = default);

    /// <summary>Forgets the saved password. The recovery keys are not touched.</summary>
    /// <param name="ct">Cancels the operation.</param>
    /// <returns>True when no password is saved any more (also when none was); false when the saved one could not be removed.</returns>
    Task<bool> ForgetAsync(CancellationToken ct = default);
}
