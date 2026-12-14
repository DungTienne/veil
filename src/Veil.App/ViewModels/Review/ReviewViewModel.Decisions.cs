using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Veil.App.Resources;
using Veil.App.Services;
using Veil.Core.Detection;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;

namespace Veil.App.ViewModels.Review;

// What the user decides: replace or leave a value (or a place of it), the bulk bar, the method of a value, "always skip".
public sealed partial class ReviewViewModel
{
    // While above 0 a change of a decision only marks that something changed; the counts and the preview follow at the end.
    private int _batchDepth;
    private bool _batchDirty;

    // What "undo" of the notice takes back: the allowlist entries that were added and the values that were marked.
    private AllowlistUndo? _undo;

    [RelayCommand]
    private void AcceptHighConfidence() =>
        InBatch(() =>
        {
            foreach (ValueGroupViewModel group in _allGroups)
            {
                if (group.IsHighConfidence && !group.IsAllowlisted)
                {
                    group.SetAllSelected(true);
                }
            }
        });

    [RelayCommand(CanExecute = nameof(HasSelectedGroups))]
    private void BulkProcess() => SetAllSelected([.. SelectedGroups], selected: true);

    [RelayCommand(CanExecute = nameof(HasSelectedGroups))]
    private void BulkSkip() => SetAllSelected([.. SelectedGroups], selected: false);

    [RelayCommand(CanExecute = nameof(HasSelectedGroups))]
    private Task BulkAlwaysSkipAsync() => AlwaysSkipGroupsAsync([.. SelectedGroups]);

    [RelayCommand]
    private void ProcessThis()
    {
        if (SelectedGroup is { } group)
        {
            group.SetAllSelected(true);
        }
    }

    [RelayCommand]
    private void SkipThis()
    {
        if (SelectedGroup is { } group)
        {
            group.SetAllSelected(false);
        }
    }

    [RelayCommand]
    private Task AlwaysSkipAsync() => SelectedGroup is { } group ? AlwaysSkipGroupsAsync([group]) : Task.CompletedTask;

    [RelayCommand]
    private void ShowMoreOccurrences() => SelectedGroup?.ShowMoreOccurrencesCommand.Execute(null);

    [RelayCommand]
    private void SetOverride(OverrideChoice? choice)
    {
        if (SelectedGroup is { } group && choice is not null)
        {
            group.OverrideChoice = choice;
        }
    }

    // The header checkbox: everything in the table is replaced, unless that is already so, then nothing is.
    [RelayCommand]
    private void ToggleAllFiltered() => SetAllSelected(FilteredGroups, selected: AllFilteredChecked != true);

    [RelayCommand]
    private void DismissNotice()
    {
        _undo = null;
        ShowNotice(ReviewNoticeKind.None, null);
    }

    [RelayCommand]
    private async Task UndoNoticeAsync()
    {
        if (_undo is not { } undo)
        {
            return;
        }

        await _allowlistGate.WaitAsync(_lifetime.Token);
        try
        {
            Profile reverted = _profile;
            if (undo.Entries.Count > 0)
            {
                var added = new HashSet<AllowlistEntry>(undo.Entries, ReferenceEqualityComparer.Instance);
                reverted = _profile with { Allowlist = [.. _profile.Allowlist.Where(entry => !added.Contains(entry))] };

                // The stored profile may have been edited on the rules screen since, so the change is made on what is stored (by value).
                var addedValues = new HashSet<AllowlistEntry>(undo.Entries);
                if (!await SaveAllowlistChangeAsync(stored => stored with { Allowlist = [.. stored.Allowlist.Where(entry => !addedValues.Contains(entry))] }))
                {
                    ShowNotice(ReviewNoticeKind.Error, Strings.Review_Notice_SaveFailed_Text);
                    return;
                }
            }

            _profile = reverted;
            // The rows may have been built again since; find them by their key.
            var keys = new HashSet<ValueGroupKey>(undo.Keys);
            _allowlistedKeys.ExceptWith(keys);
            foreach (ValueGroupViewModel group in _allGroups)
            {
                if (keys.Contains(group.Key))
                {
                    group.SetAllowlisted(false);
                }
            }

            _undo = null;
            ShowNotice(ReviewNoticeKind.None, null);
            AfterDecisionChange();
            LogAllowlistUndone(undo.Entries.Count);
            if (undo.Entries.Count > 0)
            {
                ProfileChanged?.Invoke(this, _profile);
            }
        }
        catch (OperationCanceledException)
        {
            // The review was disposed.
        }
        finally
        {
            _allowlistGate.Release();
        }
    }

    /// <summary>
    /// Puts the values on the allowlist of the profile and saves the profile at once. The values stay in the table as
    /// "exception" and are not replaced. When the profile cannot be saved nothing changes and an error notice is shown.
    /// </summary>
    /// <param name="groups">The values.</param>
    /// <returns>A task that completes when the profile is saved and the table is updated.</returns>
    internal async Task AlwaysSkipGroupsAsync(IReadOnlyList<ValueGroupViewModel> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);

        List<ValueGroupViewModel> targets = [.. groups.Where(group => !group.IsAllowlisted).Distinct()];
        if (targets.Count == 0)
        {
            return;
        }

        try
        {
            await _allowlistGate.WaitAsync(_lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            // A value that the allowlist covers already (it was added before) needs no new entry, only the mark.
            var current = new Allowlist(_profile.Allowlist);
            var entries = new List<AllowlistEntry>();
            foreach (ValueGroupViewModel group in targets)
            {
                if (!current.IsAllowed(group.Data.Occurrences[0].Finding))
                {
                    entries.Add(new AllowlistEntry(group.RawValue));
                }
            }

            Profile updated = entries.Count == 0 ? _profile : _profile with { Allowlist = [.. _profile.Allowlist, .. entries] };
            if (entries.Count > 0 && !await SaveAllowlistChangeAsync(stored => AddEntries(stored, entries)))
            {
                _undo = null;
                ShowNotice(ReviewNoticeKind.Error, Strings.Review_Notice_SaveFailed_Text);
                return;
            }

            _profile = updated;
            InBatch(() =>
            {
                foreach (ValueGroupViewModel group in targets)
                {
                    _allowlistedKeys.Add(group.Key);
                    group.SetAllowlisted(true);
                }

                _batchDirty = true;
            });

            _undo = new AllowlistUndo(entries, [.. targets.Select(group => group.Key)]);
            ShowNotice(
                ReviewNoticeKind.AllowlistAdded,
                string.Format(CultureInfo.CurrentCulture, _noticeAllowlistedFormat, FileSizeFormatter.FormatCount(targets.Count), _profile.Name));
            LogAllowlistSaved(entries.Count, targets.Count);
            if (entries.Count > 0)
            {
                ProfileChanged?.Invoke(this, _profile);
            }
        }
        finally
        {
            _allowlistGate.Release();
        }
    }

    // Adds what is not on the stored allowlist yet, so a value the user added on the rules screen is not listed twice.
    private static Profile AddEntries(Profile stored, IReadOnlyList<AllowlistEntry> entries)
    {
        var existing = new Allowlist(stored.Allowlist);
        AllowlistEntry[] missing = [.. entries.Where(entry => !existing.ContainsValue(entry.Value))];
        return missing.Length == 0 ? stored : stored with { Allowlist = [.. stored.Allowlist, .. missing] };
    }

    // The review keeps the profile it was opened with; only this write goes through the active profile service, so the rules
    // screen and the paste text page see the change. The origin tells the clean files page that the scan is still valid.
    private async Task<bool> SaveAllowlistChangeAsync(Func<Profile, Profile> change)
    {
        try
        {
            ProfileOperationResult result = await _activeProfile.UpdateAsync(change, ProfileChangeOrigin.Review, _profile.Name, _lifetime.Token);
            if (!result.IsSuccess)
            {
                LogAllowlistSaveFailed(result.Error);
            }

            return result.IsSuccess;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            LogAllowlistSaveCrashed(exception);
            return false;
        }
    }
    private void ShowNotice(ReviewNoticeKind kind, string? text)
    {
        NoticeKind = kind;
        NoticeText = text;
    }

    private void SetAllSelected(IReadOnlyList<ValueGroupViewModel> groups, bool selected) =>
        InBatch(() =>
        {
            foreach (ValueGroupViewModel group in groups)
            {
                group.SetAllSelected(selected);
            }
        });

    // Runs changes of several values as one: the counts and the preview are updated once at the end.
    private void InBatch(Action changes)
    {
        _batchDepth++;
        try
        {
            changes();
        }
        finally
        {
            _batchDepth--;
            if (_batchDepth == 0 && _batchDirty)
            {
                _batchDirty = false;
                AfterDecisionChange();
            }
        }
    }

    // Called by a row after the user changed it.
    private void OnGroupChanged(ValueGroupViewModel group)
    {
        if (_batchDepth > 0)
        {
            _batchDirty = true;
            return;
        }

        AfterDecisionChange();
    }

    private void AfterDecisionChange()
    {
        RefreshStats();
        SchedulePreview(immediate: false);
    }

    private sealed record AllowlistUndo(IReadOnlyList<AllowlistEntry> Entries, IReadOnlyList<ValueGroupKey> Keys);
}

