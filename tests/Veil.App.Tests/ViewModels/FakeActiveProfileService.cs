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

    public event EventHandler? PendingUpgradeChanged;

    public ProfileUpgradeNotice? PendingUpgrade { get; private set; }

    /// <summary>Gets or sets how many kinds the next import reports as added by the upgrade.</summary>
    public int ImportAddedKinds { get; set; }

    /// <summary>Sets or clears the upgrade notice and raises the event, like the real service does after an upgrading load.</summary>
    public void SetPendingUpgrade(ProfileUpgradeNotice? notice)
    {
        PendingUpgrade = notice;
        PendingUpgradeChanged?.Invoke(this, EventArgs.Empty);
    }

    public void DismissUpgrade() => SetPendingUpgrade(null);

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

    /// <summary>Stores a profile without raising an event, as if another part of the app had created it.</summary>
    public void AddStored(Profile profile) => _byName[profile.Name] = profile;

    /// <summary>Gets the profile that is stored under a name (what the real service would have on disk).</summary>
    public Profile Stored(string name) => _byName[name];

    /// <summary>Gets how many times <see cref="UpdateAsync(Func{Profile, Profile}, CancellationToken)"/> was called, failures included.</summary>
    public int UpdateCount { get; private set; }

    /// <summary>Gets or sets the error every update fails with; null lets updates succeed. A failed update changes nothing.</summary>
    public ProfileErrorCode? UpdateError { get; set; }

    /// <summary>Gets or sets an exception every update throws, or null.</summary>
    public Exception? UpdateException { get; set; }

    /// <summary>Gets or sets the error every create, rename, duplicate, delete, import, export and restore fails with; null lets them succeed.</summary>
    public ProfileErrorCode? OperationError { get; set; }

    /// <summary>Gets or sets the name the profile of an import is saved under.</summary>
    public string ImportedName { get; set; } = "Đã nhập";

    /// <summary>Gets what was asked of the operations, in order, for example "Create:Tên" or "Export:C:\\a.json".</summary>
    public List<string> Operations { get; } = [];

    public Task<ProfileOperationResult> UpdateAsync(Func<Profile, Profile> change, CancellationToken ct = default) =>
        UpdateAsync(change, ProfileChangeOrigin.Editor, profileName: null, ct);

    public Task<ProfileOperationResult> UpdateAsync(Func<Profile, Profile> change, ProfileChangeOrigin origin, string? profileName, CancellationToken ct = default)
    {
        UpdateCount++;
        if (UpdateException is { } exception)
        {
            return Task.FromException<ProfileOperationResult>(exception);
        }

        if (UpdateError is { } error)
        {
            return Task.FromResult(new ProfileOperationResult(null, error));
        }

        Profile updated = change(Current);
        Raise(updated, ProfileChangeReason.Edited, origin);
        return Task.FromResult(new ProfileOperationResult(updated.Name, null));
    }

    public Task<ProfileOperationResult> CreateAsync(string name, CancellationToken ct = default)
    {
        Operations.Add("Create:" + name);
        return Operate(() => Add(DefaultProfile.Create(name)));
    }

    public Task<ProfileOperationResult> RenameAsync(string newName, CancellationToken ct = default)
    {
        Operations.Add("Rename:" + newName);
        return Operate(() =>
        {
            _byName.Remove(Current.Name);
            Profile renamed = Current with { Name = newName };
            _byName[newName] = renamed;
            RaiseNamesChanged();
            Raise(renamed, ProfileChangeReason.Edited);
            return newName;
        });
    }

    public Task<ProfileOperationResult> DuplicateAsync(CancellationToken ct = default)
    {
        Operations.Add("Duplicate");
        return Operate(() => Add(Current with { Name = Current.Name + " (bản sao)" }));
    }

    public Task<ProfileOperationResult> DeleteAsync(CancellationToken ct = default)
    {
        Operations.Add("Delete");
        return Operate(() =>
        {
            _byName.Remove(Current.Name);
            if (_byName.Count == 0)
            {
                return Add(DefaultProfile.Create("Mặc định"));
            }

            RaiseNamesChanged();
            Profile next = _byName[Names[0]];
            Raise(next, ProfileChangeReason.Selected);
            return next.Name;
        });
    }

    public Task<ProfileOperationResult> ImportAsync(string path, CancellationToken ct = default)
    {
        Operations.Add("Import:" + path);
        return Operate(() => Add(DefaultProfile.Create(ImportedName)), ImportAddedKinds);
    }

    public Task<ProfileOperationResult> ExportAsync(string path, CancellationToken ct = default)
    {
        Operations.Add("Export:" + path);
        return Operate(() => Current.Name);
    }

    public Task<ProfileOperationResult> RestoreDefaultAsync(CancellationToken ct = default)
    {
        Operations.Add("RestoreDefault");
        return Operate(() =>
        {
            Profile restored = DefaultProfile.Create(Current.Name);
            Raise(restored, ProfileChangeReason.Edited);
            return restored.Name;
        });
    }

    private string Add(Profile profile)
    {
        _byName[profile.Name] = profile;
        RaiseNamesChanged();
        Raise(profile, ProfileChangeReason.Selected);
        return profile.Name;
    }

    private Task<ProfileOperationResult> Operate(Func<string> run, int addedKinds = 0) =>
        Task.FromResult(OperationError is { } error ? new ProfileOperationResult(null, error) : new ProfileOperationResult(run(), null, addedKinds));
}
