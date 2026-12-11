using System.Text;
using Veil.Core.Detection;
using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>The outcome of scanning a batch of files with one profile.</summary>
/// <param name="Profile">The profile the files were scanned with.</param>
/// <param name="Files">One result per input path, in the order the paths were given.</param>
/// <param name="InvalidRules">Enabled rules that were skipped because they are invalid (rule id and reason only).</param>
/// <param name="TimedOutRuleIds">Ids of regex rules that ran out of time on some segment, so their matches may be incomplete.</param>
/// <param name="Duration">How long the whole scan took.</param>
public sealed record ScanJob(
    Profile Profile,
    IReadOnlyList<FileScanResult> Files,
    IReadOnlyList<InvalidRule> InvalidRules,
    IReadOnlyList<string> TimedOutRuleIds,
    TimeSpan Duration)
{
    // Overrides the synthesized printing: the profile holds allowlist values and keywords, the files hold findings.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Profile = ").Append(Profile.Name)
            .Append(", Files = ").Append(Files.Count)
            .Append(", InvalidRules = ").Append(InvalidRules.Count)
            .Append(", TimedOutRuleIds = ").Append(TimedOutRuleIds.Count)
            .Append(", Duration = ").Append(Duration);
        return true;
    }
}
