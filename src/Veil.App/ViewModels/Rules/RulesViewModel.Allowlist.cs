using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Veil.Core.Detection;
using Veil.Core.Model;
using Veil.Core.Profiles;

namespace Veil.App.ViewModels.Rules;

// The allowlist: adding a value (Enter in the box), removing one, and the undo of a removal.
public sealed partial class RulesViewModel
{
    /// <inheritdoc />
    async Task IRuleRowOwner.RemoveAllowlistEntryAsync(AllowlistEntryViewModel entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        AllowlistEntry target = entry.Entry;
        int index = -1;
        ProfileErrorCode? error = await SaveAsync(profile =>
        {
            index = IndexOfEntry(profile, target);
            return index < 0 ? profile : profile with { Allowlist = [.. profile.Allowlist.Where((_, position) => position != index)] };
        });
        if (error is { } code)
        {
            ShowNotice(RulesNoticeKind.Error, ProfileErrorText.For(code));
            return;
        }

        if (index >= 0)
        {
            int originalIndex = index;
            ShowNotice(
                RulesNoticeKind.AllowlistRemoved,
                string.Format(CultureInfo.CurrentCulture, _allowlistRemovedFormat, target.Value),
                () => RestoreEntryAsync(target, originalIndex));
            LogAllowlistValueRemoved();
        }
    }

    [RelayCommand]
    private async Task AddAllowlistAsync()
    {
        string value = NewAllowlistValue.Trim();
        if (value.Length == 0)
        {
            return;
        }

        // Numbers are compared by their digits, so "1900 6868" and "19006868" are the same value.
        if (new Allowlist(_profiles.Current.Allowlist).ContainsValue(value))
        {
            AllowlistError = string.Format(CultureInfo.CurrentCulture, _allowlistDuplicateFormat, value);
            return;
        }

        var entry = new AllowlistEntry(value, string.IsNullOrWhiteSpace(NewAllowlistNote) ? null : NewAllowlistNote.Trim());
        ProfileErrorCode? error = await SaveAsync(profile =>
            new Allowlist(profile.Allowlist).ContainsValue(value) ? profile : profile with { Allowlist = [.. profile.Allowlist, entry] });
        if (error is { } code)
        {
            ShowNotice(RulesNoticeKind.Error, ProfileErrorText.For(code));
            return;
        }

        NewAllowlistValue = string.Empty;
        NewAllowlistNote = string.Empty;
        AllowlistError = null;
    }

    private async Task RestoreEntryAsync(AllowlistEntry entry, int index)
    {
        ProfileErrorCode? error = await SaveAsync(profile =>
        {
            if (new Allowlist(profile.Allowlist).ContainsValue(entry.Value))
            {
                return profile;
            }

            List<AllowlistEntry> entries = [.. profile.Allowlist];
            entries.Insert(Math.Clamp(index, 0, entries.Count), entry);
            return profile with { Allowlist = entries };
        });
        if (error is { } code)
        {
            ShowNotice(RulesNoticeKind.Error, ProfileErrorText.For(code));
        }
    }

    private static int IndexOfEntry(Profile profile, AllowlistEntry entry)
    {
        for (int index = 0; index < profile.Allowlist.Count; index++)
        {
            if (profile.Allowlist[index] == entry)
            {
                return index;
            }
        }

        return -1;
    }
}
