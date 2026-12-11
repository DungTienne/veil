namespace Veil.Core.Model;

/// <summary>
/// Where one approved finding was replaced and how. It never holds the original value or the replacement, only the place,
/// the kind and the method.
/// </summary>
/// <param name="File">Full path of the new file.</param>
/// <param name="Location">Where the replaced text was, in the source file (formatted for people by the App).</param>
/// <param name="Kind">The kind of data that was replaced.</param>
/// <param name="RuleId">Id of the rule that found it, or null for built-in detection without a rule.</param>
/// <param name="Method">How the value was replaced (the method of the rule).</param>
public sealed record ReportLocation(string File, Location Location, FindingKind Kind, string? RuleId, RedactionMethod Method);
