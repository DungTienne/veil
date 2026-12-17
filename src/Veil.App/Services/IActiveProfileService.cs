using Veil.Core.Model;
using Veil.Core.Profiles;

namespace Veil.App.Services;

/// <summary>
/// Holds the profile the whole app uses (the last one chosen) and is the one place that changes profiles, so the rules,
/// clean files, paste text and review screens always agree. Failures are returned as <see cref="ProfileOperationResult"/>
/// with the profile in use unchanged. Events are raised on the UI thread.
/// </summary>
public interface IActiveProfileService
{
    /// <summary>Occurs when the profile in use changes: another profile was chosen, or the one in use was edited.</summary>
    event EventHandler<ProfileChangedEventArgs>? CurrentChanged;

    /// <summary>Occurs when the list of profile names changes (created, renamed, deleted, imported, or read the first time).</summary>
    event EventHandler? NamesChanged;

    /// <summary>Occurs when <see cref="PendingUpgrade"/> is set or cleared.</summary>
    event EventHandler? PendingUpgradeChanged;

    /// <summary>
    /// Gets the notice that the profile in use or one just chosen got new built-in kinds, until the user has seen it
    /// (<see cref="DismissUpgrade"/>); null when there is nothing to tell. A profile is upgraded and written back once, so
    /// the notice is made once per profile file. An import reports its upgrade in the operation result instead.
    /// </summary>
    ProfileUpgradeNotice? PendingUpgrade { get; }

    /// <summary>Gets the profile in use. Until <see cref="InitializeAsync"/> is done it is the built-in default profile.</summary>
    Profile Current { get; }

    /// <summary>Gets the names of the profiles the user can choose from, sorted without regard to case.</summary>
    IReadOnlyList<string> Names { get; }

    /// <summary>
    /// Reads the profile folder and the settings and makes the last used profile (or the default one) current. Safe to call
    /// again and from several places: later calls wait for the first. Failures fall back to the built-in default profile.
    /// </summary>
    /// <param name="ct">Cancels the wait of this caller (the work itself goes on).</param>
    Task InitializeAsync(CancellationToken ct = default);

    /// <summary>Clears <see cref="PendingUpgrade"/> once the user has seen or dismissed it.</summary>
    void DismissUpgrade();

    /// <summary>Makes another profile current and remembers it as the last used one.</summary>
    /// <param name="name">The profile name (case-insensitive).</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <returns>The name of the profile now in use, or the error (the current profile stays).</returns>
    Task<ProfileOperationResult> SelectAsync(string name, CancellationToken ct = default);

    /// <summary>Changes the profile in use and saves it at once. Updates take turns, so none is lost.</summary>
    /// <param name="change">Returns the new profile for the current one; runs while other operations wait.</param>
    /// <param name="ct">Cancels the operation.</param>
    Task<ProfileOperationResult> UpdateAsync(Func<Profile, Profile> change, CancellationToken ct = default);

    /// <summary>Changes a profile and saves it at once; the profile in use is raised as <see cref="ProfileChangeReason.Edited"/> when it is the one changed.</summary>
    /// <param name="change">Returns the new profile for the stored one; runs while other operations wait.</param>
    /// <param name="origin">Who changes it; a <see cref="ProfileChangeOrigin.Review"/> change does not make a scan stale.</param>
    /// <param name="profileName">The profile to change; null means the one in use. Another profile is changed on disk only and raises no event.</param>
    /// <param name="ct">Cancels the operation.</param>
    Task<ProfileOperationResult> UpdateAsync(Func<Profile, Profile> change, ProfileChangeOrigin origin, string? profileName, CancellationToken ct = default);

    /// <summary>Creates a profile like the default one (four built-in kinds on, no custom rules, no exceptions) and makes it current.</summary>
    /// <param name="name">The new name; must not be used by another profile.</param>
    /// <param name="ct">Cancels the operation.</param>
    Task<ProfileOperationResult> CreateAsync(string name, CancellationToken ct = default);

    /// <summary>Renames the profile in use.</summary>
    /// <param name="newName">The new name; must not be used by another profile.</param>
    /// <param name="ct">Cancels the operation.</param>
    Task<ProfileOperationResult> RenameAsync(string newName, CancellationToken ct = default);

    /// <summary>Copies the profile in use under the name "Name (bản sao)" (numbered when taken) and makes the copy current.</summary>
    /// <param name="ct">Cancels the operation.</param>
    Task<ProfileOperationResult> DuplicateAsync(CancellationToken ct = default);

    /// <summary>Deletes the profile in use and makes the first remaining one current (the default one is created again when none is left).</summary>
    /// <param name="ct">Cancels the operation.</param>
    Task<ProfileOperationResult> DeleteAsync(CancellationToken ct = default);

    /// <summary>
    /// Imports a profile file and makes it current; a name that is used gets a number: "Name (2)". The result tells how many
    /// built-in kinds were added because the file came from an older version.
    /// </summary>
    /// <param name="path">The profile JSON file; it is only read.</param>
    /// <param name="ct">Cancels the operation.</param>
    Task<ProfileOperationResult> ImportAsync(string path, CancellationToken ct = default);

    /// <summary>Writes the profile in use to a JSON file.</summary>
    /// <param name="path">Where to write the file.</param>
    /// <param name="ct">Cancels the operation.</param>
    Task<ProfileOperationResult> ExportAsync(string path, CancellationToken ct = default);

    /// <summary>Overwrites the default profile with the built-in one. When it is the profile in use, that is raised as an edit.</summary>
    /// <param name="ct">Cancels the operation.</param>
    Task<ProfileOperationResult> RestoreDefaultAsync(CancellationToken ct = default);
}
