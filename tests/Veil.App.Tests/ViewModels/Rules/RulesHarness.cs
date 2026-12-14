using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.Resources;
using Veil.App.Tests.ViewModels.CleanFiles;
using Veil.App.ViewModels.Rules;
using Veil.Core.Model;
using Veil.Core.Profiles;

namespace Veil.App.Tests.ViewModels.Rules;

/// <summary>The rules page view model with hand-written fakes around it, and builders for profiles and rules.</summary>
internal sealed class RulesHarness
{
    public RulesHarness(Profile? current = null, params Profile[] others)
    {
        Profiles = new FakeActiveProfileService(current ?? DefaultProfile.Create(Strings.Profile_Default_Name));
        foreach (Profile other in others)
        {
            Profiles.AddStored(other);
        }

        ViewModel = new RulesViewModel(Profiles, Dialogs, Pickers, Time, NullLogger<RulesViewModel>.Instance);
    }

    public FakeActiveProfileService Profiles { get; }

    public FakeDialogService Dialogs { get; } = new();

    public FakeFilePickerService Pickers { get; } = new();

    public ManualTimeProvider Time { get; } = new();

    public RulesViewModel ViewModel { get; }

    /// <summary>Gets the profile as the fake has stored it now.</summary>
    public Profile Stored => Profiles.Current;

    public static Profile DefaultWith(params Rule[] customRules)
    {
        Profile profile = DefaultProfile.Create(Strings.Profile_Default_Name);
        return profile with { Rules = [.. profile.Rules, .. customRules] };
    }

    public static KeywordRule Keyword(string id, string name, params string[] values) =>
        new(id, name, Enabled: true, new RedactionOptions(RedactionMethod.Pseudonym, "KHACH_HANG"), values);

    public static PatternRule Pattern(string id, string name, string pattern, bool isRegex = false) =>
        new(id, name, Enabled: true, new RedactionOptions(RedactionMethod.Label, "MA_KH"), pattern, isRegex);

    public static ColumnRule Column(string id, string name, string header) =>
        new(id, name, Enabled: true, new RedactionOptions(RedactionMethod.Remove), header);

    public static RowConditionRule Row(string id, string name, string header, string value) =>
        new(id, name, Enabled: false, new RedactionOptions(RedactionMethod.Remove), header, value);

    public static LabelRule Label(string id, string name, params string[] labels) =>
        new(id, name, Enabled: true, new RedactionOptions(RedactionMethod.Pseudonym, "NGUOI_LIEN_HE"), labels, LabelValueEnd.EndOfLine);

    public CustomRuleRowViewModel CustomRow(string id) => ViewModel.CustomRules.Single(row => row.RuleId == id);

    public BuiltInRuleRowViewModel BuiltInRow(FindingKind kind) => ViewModel.BuiltInRules.Single(row => row.Kind == kind);

    public Rule StoredRule(string id) => Stored.Rules.Single(rule => rule.Id == id);
}
