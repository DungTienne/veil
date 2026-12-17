using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Veil.App.Resources;
using Veil.Core.Model;

namespace Veil.App.ViewModels.Rules;

/// <summary>A row of "Tự nhận diện": one built-in kind of data with its switch and its method. A change is saved at once.</summary>
public sealed partial class BuiltInRuleRowViewModel : ViewModelBase
{
    private readonly IRuleRowOwner _owner;

    // True while the row is set from outside (the profile changed, or a failed save is put back): no save is asked for.
    private bool _applying;
    private string? _label;

    internal BuiltInRuleRowViewModel(BuiltInRule rule, IRuleRowOwner owner)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(owner);

        _owner = owner;
        RuleId = rule.Id;
        Kind = rule.Kind;
        Chip = new KindChip(rule.Kind, Capitalize(ProfileSummaryFormatter.KindName(rule.Kind)));
        Title = TitleFor(rule.Kind);
        Caption = CaptionFor(rule.Kind);

        _label = rule.Redaction.Label;
        Methods = RedactionMethodTexts.Options(rule.Kind, _label);
        IsEnabled = rule.Enabled;
        SelectedMethod = Methods.First(option => option.Method == rule.Redaction.Method);
    }

    /// <summary>Gets the id of the rule in the profile.</summary>
    public string RuleId { get; }

    /// <summary>Gets the kind of data the row controls.</summary>
    public FindingKind Kind { get; }

    /// <summary>Gets the chip with the icon and the short name of the kind.</summary>
    public KindChip Chip { get; }

    /// <summary>Gets the title of the row, for example "Số điện thoại".</summary>
    public string Title { get; }

    /// <summary>Gets the line under the title that says what is found.</summary>
    public string Caption { get; }

    /// <summary>Gets the six methods the user can choose from, each with an example.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<RedactionMethodOption> Methods { get; private set; }

    /// <summary>Gets or sets a value indicating whether the kind is looked for; changing it saves the profile.</summary>
    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    /// <summary>Gets or sets the method of the kind; changing it saves the profile.</summary>
    [ObservableProperty]
    public partial RedactionMethodOption? SelectedMethod { get; set; }

    /// <summary>Sets the row from the rule, without asking for a save.</summary>
    /// <param name="rule">The rule as it is stored now.</param>
    internal void Apply(BuiltInRule rule)
    {
        _applying = true;
        try
        {
            if (!string.Equals(_label, rule.Redaction.Label, StringComparison.Ordinal))
            {
                _label = rule.Redaction.Label;
                Methods = RedactionMethodTexts.Options(Kind, _label);
            }

            IsEnabled = rule.Enabled;
            SelectedMethod = Methods.First(option => option.Method == rule.Redaction.Method);
        }
        finally
        {
            _applying = false;
        }
    }

    /// <summary>Puts back values after a save failed, without asking for another save.</summary>
    /// <param name="enabled">The value to show.</param>
    /// <param name="method">The method to show.</param>
    internal void Restore(bool enabled, RedactionMethod method)
    {
        _applying = true;
        try
        {
            IsEnabled = enabled;
            SelectedMethod = Methods.First(option => option.Method == method);
        }
        finally
        {
            _applying = false;
        }
    }

    partial void OnIsEnabledChanged(bool oldValue, bool newValue)
    {
        if (!_applying && SelectedMethod is { } method)
        {
            _owner.OnBuiltInChanged(this, oldValue, method.Method);
        }
    }

    partial void OnSelectedMethodChanged(RedactionMethodOption? oldValue, RedactionMethodOption? newValue)
    {
        // A null selection happens when the list is replaced; it is not a choice of the user.
        if (!_applying && oldValue is not null && newValue is not null)
        {
            _owner.OnBuiltInChanged(this, IsEnabled, oldValue.Method);
        }
    }

    private static string Capitalize(string text) =>
        text.Length == 0 ? text : string.Concat(char.ToUpper(text[0], CultureInfo.CurrentCulture).ToString(), text.AsSpan(1));

    private static string TitleFor(FindingKind kind) => kind switch
    {
        FindingKind.Phone => Strings.Rules_BuiltIn_Phone_Title_Text,
        FindingKind.Email => Strings.Rules_BuiltIn_Email_Title_Text,
        FindingKind.CitizenId => Strings.Rules_BuiltIn_CitizenId_Title_Text,
        FindingKind.LegacyId => Strings.Rules_BuiltIn_LegacyId_Title_Text,
        FindingKind.Passport => Strings.Rules_BuiltIn_Passport_Title_Text,
        FindingKind.DriverLicense => Strings.Rules_BuiltIn_DriverLicense_Title_Text,
        FindingKind.TaxCode => Strings.Rules_BuiltIn_TaxCode_Title_Text,
        FindingKind.SocialInsurance => Strings.Rules_BuiltIn_SocialInsurance_Title_Text,
        FindingKind.HealthInsurance => Strings.Rules_BuiltIn_HealthInsurance_Title_Text,
        FindingKind.BankAccount => Strings.Rules_BuiltIn_BankAccount_Title_Text,
        FindingKind.PaymentCard => Strings.Rules_BuiltIn_PaymentCard_Title_Text,
        FindingKind.DateOfBirth => Strings.Rules_BuiltIn_DateOfBirth_Title_Text,
        FindingKind.LicensePlate => Strings.Rules_BuiltIn_LicensePlate_Title_Text,
        FindingKind.IpAddress => Strings.Rules_BuiltIn_IpAddress_Title_Text,
        FindingKind.MacAddress => Strings.Rules_BuiltIn_MacAddress_Title_Text,
        FindingKind.Secret => Strings.Rules_BuiltIn_Secret_Title_Text,
        _ => Strings.Kind_Custom_Name,
    };

    private static string CaptionFor(FindingKind kind) => kind switch
    {
        FindingKind.Phone => Strings.Rules_BuiltIn_Phone_Caption_Text,
        FindingKind.Email => Strings.Rules_BuiltIn_Email_Caption_Text,
        FindingKind.CitizenId => Strings.Rules_BuiltIn_CitizenId_Caption_Text,
        FindingKind.LegacyId => Strings.Rules_BuiltIn_LegacyId_Caption_Text,
        FindingKind.Passport => Strings.Rules_BuiltIn_Passport_Caption_Text,
        FindingKind.DriverLicense => Strings.Rules_BuiltIn_DriverLicense_Caption_Text,
        FindingKind.TaxCode => Strings.Rules_BuiltIn_TaxCode_Caption_Text,
        FindingKind.SocialInsurance => Strings.Rules_BuiltIn_SocialInsurance_Caption_Text,
        FindingKind.HealthInsurance => Strings.Rules_BuiltIn_HealthInsurance_Caption_Text,
        FindingKind.BankAccount => Strings.Rules_BuiltIn_BankAccount_Caption_Text,
        FindingKind.PaymentCard => Strings.Rules_BuiltIn_PaymentCard_Caption_Text,
        FindingKind.DateOfBirth => Strings.Rules_BuiltIn_DateOfBirth_Caption_Text,
        FindingKind.LicensePlate => Strings.Rules_BuiltIn_LicensePlate_Caption_Text,
        FindingKind.IpAddress => Strings.Rules_BuiltIn_IpAddress_Caption_Text,
        FindingKind.MacAddress => Strings.Rules_BuiltIn_MacAddress_Caption_Text,
        FindingKind.Secret => Strings.Rules_BuiltIn_Secret_Caption_Text,
        _ => string.Empty,
    };
}
