using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>
/// Turns the findings of one segment into findings that do not overlap. The longer span wins: a span inside another is
/// dropped, and two spans that overlap only in part become one span covering both (so no character is left unredacted)
/// that keeps the kind, rule and confidence of the longer one. On an exact tie (same start and same length) the span with
/// a context keyword or column header wins (a 12-digit number after "MST" is a tax code, not a citizen ID), then High
/// confidence, then the rule that comes first in the profile. When both or neither have a keyword the keyword is no reason
/// to prefer either.
/// </summary>
internal static class OverlapResolver
{
    /// <summary>Resolves the overlaps of the findings of one segment.</summary>
    /// <param name="segmentText">Text of the segment; the value of a merged finding is cut from it.</param>
    /// <param name="findings">Findings of the segment. The list is reordered.</param>
    /// <param name="ruleOrder">Position of each rule id in the profile; findings with an unknown rule come last.</param>
    /// <returns>Findings that do not overlap, sorted by start.</returns>
    public static List<Finding> Resolve(string segmentText, List<Finding> findings, IReadOnlyDictionary<string, int> ruleOrder)
    {
        ArgumentNullException.ThrowIfNull(segmentText);
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(ruleOrder);

        if (findings.Count < 2)
        {
            return findings;
        }

        findings.Sort((left, right) => CompareForSweep(left, right, ruleOrder));

        var result = new List<Finding>(findings.Count);
        Finding current = findings[0];
        for (int i = 1; i < findings.Count; i++)
        {
            Finding next = findings[i];
            int currentEnd = current.Start + current.Length;
            if (next.Start >= currentEnd)
            {
                result.Add(current);
                current = next;
                continue;
            }

            int nextEnd = next.Start + next.Length;
            if (nextEnd <= currentEnd)
            {
                // Inside the current span (the sort puts the longer or better span of equal starts first).
                continue;
            }

            // Partial overlap: one span covering both, described by whichever is longer.
            Finding winner = IsBetter(next, current, ruleOrder) ? next : current;
            current = winner with
            {
                Start = current.Start,
                Length = nextEnd - current.Start,
                Value = segmentText.Substring(current.Start, nextEnd - current.Start),
            };
        }

        result.Add(current);
        return result;
    }

    // Start ascending; at the same start the better span first, so the others are seen as nested.
    private static int CompareForSweep(Finding left, Finding right, IReadOnlyDictionary<string, int> ruleOrder)
    {
        int byStart = left.Start.CompareTo(right.Start);
        if (byStart != 0)
        {
            return byStart;
        }

        if (IsBetter(left, right, ruleOrder))
        {
            return -1;
        }

        return IsBetter(right, left, ruleOrder) ? 1 : 0;
    }

    private static bool IsBetter(Finding candidate, Finding other, IReadOnlyDictionary<string, int> ruleOrder)
    {
        if (candidate.Length != other.Length)
        {
            return candidate.Length > other.Length;
        }

        bool candidateHasKeyword = HasKeyword(candidate);
        if (candidateHasKeyword != HasKeyword(other))
        {
            return candidateHasKeyword;
        }

        if (candidate.Confidence != other.Confidence)
        {
            return candidate.Confidence > other.Confidence;
        }

        return OrderOf(candidate, ruleOrder) < OrderOf(other, ruleOrder);
    }

    private static bool HasKeyword(Finding finding) =>
        (finding.Evidence & (FindingEvidence.ContextKeyword | FindingEvidence.ColumnHeader)) != 0;

    private static int OrderOf(Finding finding, IReadOnlyDictionary<string, int> ruleOrder) =>
        finding.RuleId is not null && ruleOrder.TryGetValue(finding.RuleId, out int order) ? order : int.MaxValue;
}
