using Veil.Core.Detection;
using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>
/// Runs every detector of a profile over a segment, then drops overlaps and separates the findings that are on the
/// allowlist. Create one per profile; it is thread-safe and can scan segments from several threads.
/// </summary>
public sealed class Scanner
{
    private readonly IDetector[] _detectors;
    private readonly Allowlist _allowlist;
    private readonly Dictionary<string, int> _ruleOrder = new(StringComparer.Ordinal);
    private readonly (string RuleId, PatternDetector Detector)[] _patternDetectors;

    /// <summary>Creates a scanner for a profile.</summary>
    /// <param name="profile">The rules and the allowlist to apply.</param>
    /// <param name="timeProvider">Clock used to reject birth years in the future; defaults to the system clock.</param>
    /// <param name="regexTimeout">Per-segment time limit of user-written regexes; defaults to <see cref="PatternDetector.DefaultMatchTimeout"/>.</param>
    public Scanner(Profile profile, TimeProvider? timeProvider = null, TimeSpan? regexTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(profile);

        for (int i = 0; i < profile.Rules.Count; i++)
        {
            _ruleOrder.TryAdd(profile.Rules[i].Id, i);
        }

        IReadOnlyList<IDetector> builtIn = BuiltInDetectors.Create(profile.Rules, timeProvider);
        CustomRuleDetectorSet custom = CustomRuleDetectors.Create(profile.Rules, regexTimeout);
        _detectors = [.. builtIn, .. custom.Detectors];
        InvalidRules = custom.Invalid;
        _allowlist = new Allowlist(profile.Allowlist);
        _patternDetectors = [.. custom.Detectors.OfType<PatternDetector>().Select(static detector => (detector.RuleId, detector))];
    }

    /// <summary>Enabled user-defined rules that were skipped because they are invalid (rule id and reason only).</summary>
    public IReadOnlyList<InvalidRule> InvalidRules { get; }

    /// <summary>Ids of regex rules that ran out of time on at least one segment since this scanner was created.</summary>
    public IReadOnlyList<string> TimedOutRuleIds => TimedOutRuleIdsSince(null);

    /// <summary>Scans one segment.</summary>
    /// <param name="segment">The segment to scan.</param>
    /// <param name="isGenerated">
    /// Tells whether a value was produced by Veil itself (a pseudonym or fake value); such values are not reported
    /// again. Null means nothing is skipped.
    /// </param>
    /// <returns>
    /// The findings to redact and the findings that are allowed, both without overlaps and sorted by start. Every finding
    /// carries its <see cref="Finding.Context"/>, which exists in memory only.
    /// </returns>
    public SegmentScan Scan(TextSegment segment, Func<string, bool>? isGenerated = null)
    {
        ArgumentNullException.ThrowIfNull(segment);
        if (segment.Text.Length == 0)
        {
            return SegmentScan.Empty;
        }

        List<Finding>? all = null;
        foreach (IDetector detector in _detectors)
        {
            foreach (Finding finding in detector.Detect(segment))
            {
                if (isGenerated is not null && isGenerated(finding.Value))
                {
                    continue;
                }

                (all ??= []).Add(finding);
            }
        }

        if (all is null)
        {
            return SegmentScan.Empty;
        }

        // Overlaps are resolved before the allowlist so that a longer span wins whether or not it is allowed:
        // an allowed number inside a longer finding is redacted with it, and a finding inside an allowed number is dropped.
        List<Finding> resolved = OverlapResolver.Resolve(segment.Text, all, _ruleOrder);
        List<Finding>? allowed = null;
        List<Finding>? findings = null;
        foreach (Finding resolvedFinding in resolved)
        {
            // The context is cut once, after overlaps are gone, so only the findings that stay pay for it.
            // A numeric or date cell is remembered only by a finding that covers all of it (a part of the number cannot be restored as a number).
            OriginalCell? cell = segment.Cell is not null && resolvedFinding.Start == 0 && resolvedFinding.Length == segment.Text.Length
                ? segment.Cell
                : null;
            Finding finding = resolvedFinding with { Context = FindingContextBuilder.Create(segment.Text, resolvedFinding.Start, resolvedFinding.Length), Cell = cell };
            if (_allowlist.IsAllowed(finding))
            {
                (allowed ??= []).Add(finding);
            }
            else
            {
                (findings ??= []).Add(finding);
            }
        }

        return new SegmentScan(findings ?? [], allowed ?? []);
    }

    /// <summary>Copies the time-out counters so a caller can later ask which rules timed out after this point.</summary>
    internal int[] SnapshotTimeouts()
    {
        var counts = new int[_patternDetectors.Length];
        for (int i = 0; i < counts.Length; i++)
        {
            counts[i] = _patternDetectors[i].Detector.TimedOutSegments;
        }

        return counts;
    }

    /// <summary>Ids of regex rules that timed out since a snapshot (or ever, for null).</summary>
    internal List<string> TimedOutRuleIdsSince(int[]? snapshot)
    {
        var ids = new List<string>();
        for (int i = 0; i < _patternDetectors.Length; i++)
        {
            int before = snapshot is null ? 0 : snapshot[i];
            if (_patternDetectors[i].Detector.TimedOutSegments > before && !ids.Contains(_patternDetectors[i].RuleId))
            {
                ids.Add(_patternDetectors[i].RuleId);
            }
        }

        return ids;
    }
}
