using Veil.App.Services;
using Veil.Core.Model;
using Veil.Core.Profiles;

namespace Veil.App.Tests.ViewModels;

/// <summary>Hand-written fake of the profile in use: holds profiles in memory and raises the events when a test asks for it.</summary>
internal sealed class FakeActiveProfileService : IActiveProfileService
{
    private readonly Dictionary<string, Profile> _byName = new(StringComparer.OrdinalIgnoreCase);

    public FakeActiveProfileService(Profile current, params Profile[] others)
    {
        Current = current;
        _byName[current.Name] = current;
        foreach (Profile profile in others)
        {
            _byName[profile.Name] = profile;
        }
    }

    public event EventHandler<ProfileChangedEventArgs>? CurrentChanged;

    public event EventHandler? NamesChanged;

    public Profile Current { get; private set; }

    public IReadOnlyList<string> Names => [.. _byName.Keys.Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Gets the names that were chosen through <see cref="SelectAsync"/>, in order.</summary>
    public List<string> Selected { get; } = [];

    /// <summary>Gets or sets the error the next <see cref="SelectAsync"/> fails with; null lets it succeed.</summary>
    public ProfileErrorCode? SelectError { get; set; }

    /// <summary>Makes a profile current and raises <see cref="CurrentChanged"/> like the real service.</summary>
    public void Raise(Profile profile, ProfileChangeReason reason, ProfileChangeOrigin origin = ProfileChangeOrigin.Editor)
    {
        _byName[profile.Name] = profile;
        Current = profile;
        CurrentChanged?.Invoke(this, new ProfileChangedEventArgs(profile, reason, origin));
    }

    public void RaiseNamesChanged() => NamesChanged?.Invoke(this, EventArgs.Empty);

    public Task InitializeAsync(CancellationToken ct = default) => Task.CompletedTask;

    public Task<ProfileOperationResult> SelectAsync(string name, CancellationToken ct = default)
    {
        Selected.Add(name);
        if (SelectError is { } error)
        {
            return Task.FromResult(new ProfileOperationResult(null, error));
        }

        Profile profile = _byName[name];
        Raise(profile, ProfileChangeReason.Selected);
        return Task.FromResult(new ProfileOperationResult(profile.Name, null));
    }

    public Task<ProfileOperationResult> UpdateAsync(Func<Profile, Profile> change, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<ProfileOperationResult> UpdateAsync(Func<Profile, Profile> change, ProfileChangeOrigin origin, string? profileName, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<ProfileOperationResult> CreateAsync(string name, CancellationToken ct = default) => throw new NotSupportedException();

    public Task<ProfileOperationResult> RenameAsync(string newName, CancellationToken ct = default) => throw new NotSupportedException();

    public Task<ProfileOperationResult> DuplicateAsync(CancellationToken ct = default) => throw new NotSupportedException();

    public Task<ProfileOperationResult> DeleteAsync(CancellationToken ct = default) => throw new NotSupportedException();

    public Task<ProfileOperationResult> ImportAsync(string path, CancellationToken ct = default) => throw new NotSupportedException();

    public Task<ProfileOperationResult> ExportAsync(string path, CancellationToken ct = default) => throw new NotSupportedException();

    public Task<ProfileOperationResult> RestoreDefaultAsync(CancellationToken ct = default) => throw new NotSupportedException();
}
