using System.Globalization;
using System.Text;
using Veil.App.Resources;
using Veil.Core.Model;

namespace Veil.App.ViewModels.Rules;

/// <summary>Builds the texts of the redaction methods: their names and an example of what each one does to a value.</summary>
internal static class RedactionMethodTexts
{
    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _exampleFormat = CompositeFormat.Parse(Strings.Rules_Method_Example_Format);

    /// <summary>Gets all six methods in the order the drop-downs list them.</summary>
    public static IReadOnlyList<RedactionMethod> All { get; } =
    [
        RedactionMethod.Remove,
        RedactionMethod.MaskAll,
        RedactionMethod.MaskPartial,
        RedactionMethod.Label,
        RedactionMethod.Pseudonym,
        RedactionMethod.Fake,
    ];

    /// <summary>Gets the label a rule uses when it has none (the same defaults as the redaction in Core).</summary>
    /// <param name="kind">The kind of data.</param>
    public static string DefaultLabel(FindingKind kind) => kind switch
    {
        FindingKind.Phone => "SĐT",
        FindingKind.Email => "EMAIL",
        FindingKind.CitizenId => "CCCD",
        FindingKind.LegacyId => "CMND",
        _ => "DỮ_LIỆU",
    };

    /// <summary>Builds the six entries of a method drop-down.</summary>
    /// <param name="kind">The kind of data the rule finds (the custom kind for user-defined rules).</param>
    /// <param name="label">The label of the rule; blank means the default label of the kind.</param>
    /// <param name="rowCondition">True for a row condition rule, where "remove" clears the whole row.</param>
    public static IReadOnlyList<RedactionMethodOption> Options(FindingKind kind, string? label, bool rowCondition = false) =>
    [
        .. All.Select(method => new RedactionMethodOption(method, Describe(method, kind, label, rowCondition))),
    ];

    /// <summary>Describes a method with an example of its result, for example "Che toàn bộ ************".</summary>
    /// <param name="method">The method.</param>
    /// <param name="kind">The kind of data.</param>
    /// <param name="label">The label of the rule; blank means the default label of the kind.</param>
    /// <param name="rowCondition">True for a row condition rule.</param>
    public static string Describe(RedactionMethod method, FindingKind kind, string? label, bool rowCondition = false)
    {
        string name = Name(method, rowCondition);
        string? example = Example(method, kind, string.IsNullOrWhiteSpace(label) ? DefaultLabel(kind) : label.Trim());
        return example is null ? name : string.Format(CultureInfo.CurrentCulture, _exampleFormat, name, example);
    }

    /// <summary>Describes what a rule does in a table cell: the method name, and the label in brackets for the methods that use one.</summary>
    /// <param name="method">The method.</param>
    /// <param name="kind">The kind of data.</param>
    /// <param name="label">The label of the rule; blank means the default label of the kind.</param>
    /// <param name="rowCondition">True for a row condition rule.</param>
    public static string Summary(RedactionMethod method, FindingKind kind, string? label, bool rowCondition = false)
    {
        string name = Name(method, rowCondition);
        string effective = string.IsNullOrWhiteSpace(label) ? DefaultLabel(kind) : label.Trim();
        string? example = method switch
        {
            RedactionMethod.Label => $"[{effective}]",
            RedactionMethod.Pseudonym => $"[{effective}_001]",
            _ => null,
        };
        return example is null ? name : string.Format(CultureInfo.CurrentCulture, _exampleFormat, name, example);
    }

    /// <summary>Gets the name of a method.</summary>
    /// <param name="method">The method.</param>
    /// <param name="rowCondition">True for a row condition rule, where "remove" clears the whole row.</param>
    public static string Name(RedactionMethod method, bool rowCondition = false) => method switch
    {
        RedactionMethod.Remove => rowCondition ? Strings.Rules_Method_RemoveRow_Name : Strings.Rules_Method_Remove_Name,
        RedactionMethod.MaskAll => Strings.Rules_Method_MaskAll_Name,
        RedactionMethod.MaskPartial => Strings.Rules_Method_MaskPartial_Name,
        RedactionMethod.Label => Strings.Rules_Method_Label_Name,
        RedactionMethod.Pseudonym => Strings.Rules_Method_Pseudonym_Name,
        RedactionMethod.Fake => Strings.Rules_Method_Fake_Name,
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Unknown redaction method."),
    };

    // Examples are made-up values that follow what the redaction in Core does to the kind (mask lengths, what stays visible).
    private static string? Example(RedactionMethod method, FindingKind kind, string label) => method switch
    {
        RedactionMethod.Remove => null,
        RedactionMethod.MaskAll => kind switch
        {
            FindingKind.Phone => "**********",
            FindingKind.Email => "*****@*****.***",
            FindingKind.CitizenId => "************",
            FindingKind.LegacyId => "*********",
            _ => "********",
        },
        RedactionMethod.MaskPartial => kind switch
        {
            FindingKind.Phone => "091****678",
            FindingKind.Email => "n*****@congty.vn",
            FindingKind.CitizenId => "*********123",
            FindingKind.LegacyId => "******123",
            _ => "N******n",
        },
        RedactionMethod.Label => $"[{label}]",
        RedactionMethod.Pseudonym => $"[{label}_001]",
        RedactionMethod.Fake => kind switch
        {
            FindingKind.Phone => "0356 789 012",
            FindingKind.Email => "user@example.com",
            FindingKind.CitizenId => "079201234567",
            FindingKind.LegacyId => "012345678",
            _ => null,
        },
        _ => null,
    };
}
