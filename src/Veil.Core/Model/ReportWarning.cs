using Veil.Core.Detection;

namespace Veil.Core.Model;

/// <summary>
/// One warning of the batch report. The App turns it into a sentence. It holds ids, names of sheets, codes and counts only,
/// never a value found in a document.
/// </summary>
/// <param name="Kind">What the warning is about.</param>
/// <param name="Subject">The rule id or the sheet name the warning is about; null when it is about the whole file or job.</param>
/// <param name="Count">How many items the warning is about; 0 when it does not count anything.</param>
/// <param name="RuleError">Why a rule is invalid, for <see cref="ReportWarningKind.InvalidRule"/>; <see cref="CustomRuleError.None"/> otherwise.</param>
public sealed record ReportWarning(
    ReportWarningKind Kind,
    string? Subject = null,
    int Count = 0,
    CustomRuleError RuleError = CustomRuleError.None);
