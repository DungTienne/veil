using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Veil.App.Resources;
using Veil.Core.Model;
using Veil.Core.Profiles;

namespace Veil.App.ViewModels.Rules;

// Changes of the rows of rules: the built-in kinds and the custom rules.
public sealed partial class RulesViewModel
{
    /// <inheritdoc />
    void IRuleRowOwner.OnBuiltInChanged(BuiltInRuleRowViewModel row, bool previousEnabled, RedactionMethod previousMethod) =>
        Track(SaveBuiltInAsync(row, previousEnabled, previousMethod));

    /// <inheritdoc />
    void IRuleRowOwner.OnCustomEnabledChanged(CustomRuleRowViewModel row, bool previousEnabled) =>
        Track(SaveCustomEnabledAsync(row, previousEnabled));

    /// <inheritdoc />
    async Task IRuleRowOwner.EditCustomRuleAsync(CustomRuleRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        Rule? stored = _profiles.Current.Rules.FirstOrDefault(rule => rule.Id == row.RuleId);
        if (stored is not null)
        {
            await ShowEditorAsync(stored);
        }
    }

    /// <inheritdoc />
    async Task IRuleRowOwner.DuplicateCustomRuleAsync(CustomRuleRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        string id = row.RuleId;
        ProfileErrorCode? error = await SaveAsync(profile =>
        {
            Rule? source = profile.Rules.FirstOrDefault(rule => rule.Id == id);
            if (source is null)
            {
                return profile;
            }

            // The name is chosen against the stored profile, which may have changed since the row was shown.
            Rule copy = source with { Id = RuleIds.NewCustomId(), Name = UniqueCopyName(source.Name, profile.Rules.Select(rule => rule.Name)) };
            return profile with { Rules = [.. profile.Rules, copy] };
        });
        if (error is { } code)
        {
            ShowNotice(RulesNoticeKind.Error, ProfileErrorText.For(code));
        }
    }

    /// <inheritdoc />
    async Task IRuleRowOwner.DeleteCustomRuleAsync(CustomRuleRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        string id = row.RuleId;
        Rule? removed = null;
        int index = -1;
        ProfileErrorCode? error = await SaveAsync(profile =>
        {
            index = IndexOfRule(profile, id);
            if (index < 0)
            {
                return profile;
            }

            removed = profile.Rules[index];
            return profile with { Rules = [.. profile.Rules.Where((_, position) => position != index)] };
        });
        if (error is { } code)
        {
            ShowNotice(RulesNoticeKind.Error, ProfileErrorText.For(code));
            return;
        }

        if (removed is { } deleted)
        {
            int originalIndex = index;
            ShowNotice(
                RulesNoticeKind.RuleDeleted,
                string.Format(CultureInfo.CurrentCulture, _ruleDeletedFormat, deleted.Name),
                () => RestoreRuleAsync(deleted, originalIndex));
            LogRuleDeleted();
        }
    }

    [RelayCommand]
    private Task AddCustomRuleAsync() => ShowEditorAsync(null);

    // Opens the rule form for a new rule (existing is null) or for a stored one, and saves what the user accepts.
    private async Task ShowEditorAsync(Rule? existing)
    {
        // The names of the other custom rules: the built-in rows carry the names of their kinds, not these.
        IEnumerable<string> takenNames = _profiles.Current.Rules
            .Where(rule => CustomRuleTypeInfo.Of(rule) is not null && rule.Id != existing?.Id)
            .Select(rule => rule.Name);

        using var editor = new RuleEditorViewModel(existing, takenNames, _timeProvider, _logger);
        Rule? result = await _dialogs.ShowAsync(editor);
        if (result is null)
        {
            return;
        }

        ProfileErrorCode? error = await SaveAsync(profile => existing is null
            ? profile.Rules.Any(rule => rule.Id == result.Id) ? profile : profile with { Rules = [.. profile.Rules, result] }
            : ReplaceRule(profile, result.Id, stored => result with { Enabled = stored.Enabled }));
        if (error is { } code)
        {
            ShowNotice(RulesNoticeKind.Error, ProfileErrorText.For(code));
        }
    }

    private async Task SaveBuiltInAsync(BuiltInRuleRowViewModel row, bool previousEnabled, RedactionMethod previousMethod)
    {
        string id = row.RuleId;
        bool enabled = row.IsEnabled;
        RedactionMethod method = row.SelectedMethod?.Method ?? previousMethod;
        ProfileErrorCode? error = await SaveAsync(profile => ReplaceRule(
            profile,
            id,
            rule => rule is BuiltInRule builtIn ? builtIn with { Enabled = enabled, Redaction = WithMethod(builtIn, method) } : rule));
        if (error is { } code)
        {
            row.Restore(previousEnabled, previousMethod);
            ShowNotice(RulesNoticeKind.Error, ProfileErrorText.For(code));
        }
    }

    private async Task SaveCustomEnabledAsync(CustomRuleRowViewModel row, bool previousEnabled)
    {
        string id = row.RuleId;
        bool enabled = row.IsEnabled;
        ProfileErrorCode? error = await SaveAsync(profile => ReplaceRule(profile, id, rule => rule with { Enabled = enabled }));
        if (error is { } code)
        {
            row.Restore(previousEnabled);
            ShowNotice(RulesNoticeKind.Error, ProfileErrorText.For(code));
        }
    }

    // Puts a deleted rule back where it was (or at the end when the list is shorter now).
    private async Task RestoreRuleAsync(Rule rule, int index)
    {
        ProfileErrorCode? error = await SaveAsync(profile =>
        {
            if (IndexOfRule(profile, rule.Id) >= 0)
            {
                return profile;
            }

            List<Rule> rules = [.. profile.Rules];
            rules.Insert(Math.Clamp(index, 0, rules.Count), rule);
            return profile with { Rules = rules };
        });
        if (error is { } code)
        {
            ShowNotice(RulesNoticeKind.Error, ProfileErrorText.For(code));
        }
    }

    private static int IndexOfRule(Profile profile, string id)
    {
        for (int index = 0; index < profile.Rules.Count; index++)
        {
            if (profile.Rules[index].Id == id)
            {
                return index;
            }
        }

        return -1;
    }

    private static Profile ReplaceRule(Profile profile, string id, Func<Rule, Rule> change) =>
        profile with { Rules = [.. profile.Rules.Select(rule => rule.Id == id ? change(rule) : rule)] };

    // Label and pseudonym need a label: a rule that has none gets the default of its kind. Other methods keep what is stored.
    private static RedactionOptions WithMethod(BuiltInRule rule, RedactionMethod method)
    {
        if (rule.Redaction.Method == method)
        {
            return rule.Redaction;
        }

        string? label = rule.Redaction.Label;
        if (method is RedactionMethod.Label or RedactionMethod.Pseudonym && string.IsNullOrWhiteSpace(label))
        {
            label = RedactionMethodTexts.DefaultLabel(rule.Kind);
        }

        return new RedactionOptions(method, label);
    }

    // "Name (bản sao)", then "Name (bản sao 2)" and so on until the name is free (names are compared without regard to case).
    private static string UniqueCopyName(string name, IEnumerable<string> existingNames)
    {
        var taken = new HashSet<string>(existingNames, StringComparer.OrdinalIgnoreCase);
        string candidate = string.Format(CultureInfo.CurrentCulture, _copyNameFormat, name);
        for (int number = 2; taken.Contains(candidate); number++)
        {
            candidate = string.Format(CultureInfo.CurrentCulture, _copyNumberedFormat, name, number);
        }

        return candidate;
    }
}
