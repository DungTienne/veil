using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds the matches of a <see cref="PatternRule"/>: a simple mask or a user-written regular expression.
/// A segment whose regex runs longer than the timeout is skipped and counted in <see cref="TimedOutSegments"/>.
/// </summary>
public sealed class PatternDetector : IDetector
{
    /// <summary>Longest time one regex may spend on one segment unless another timeout is given: 200 ms.</summary>
    public static readonly TimeSpan DefaultMatchTimeout = TimeSpan.FromMilliseconds(200);

    private readonly string _ruleId;
    private readonly Regex _regex;
    private int _timedOutSegments;

    /// <summary>Creates the detector.</summary>
    /// <param name="rule">The pattern rule.</param>
    /// <param name="matchTimeout">Per-segment time limit of a user-written regex; defaults to <see cref="DefaultMatchTimeout"/>. Masks are not limited.</param>
    /// <exception cref="ArgumentException">The pattern is blank or is not a valid regular expression. The message never contains the pattern.</exception>
    public PatternDetector(PatternRule rule, TimeSpan? matchTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        _ruleId = rule.Id;
        const RegexOptions Options = RegexOptions.Compiled | RegexOptions.CultureInvariant;
        if (string.IsNullOrWhiteSpace(rule.Pattern))
        {
            throw new ArgumentException("The pattern must not be blank.", nameof(rule));
        }

        try
        {
            _regex = rule.IsRegex
                ? new Regex(rule.Pattern, Options, matchTimeout ?? DefaultMatchTimeout)
                : new Regex(PatternMask.ToRegex(rule.Pattern), Options | RegexOptions.IgnoreCase);
        }
        catch (ArgumentException)
        {
            // The parser's message quotes the pattern, so it is not passed on.
            throw new ArgumentException("The pattern is not a valid regular expression.", nameof(rule));
        }
    }

    /// <summary>Id of the rule this detector runs.</summary>
    public string RuleId => _ruleId;

    /// <summary>The number of segments skipped (or cut short) because the regex hit its time limit.</summary>
    public int TimedOutSegments => Volatile.Read(ref _timedOutSegments);

    /// <inheritdoc />
    public IEnumerable<Finding> Detect(TextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        if (segment.Text.Length == 0)
        {
            return [];
        }

        ComposedText composed = ComposedText.From(segment.Text);
        List<Finding>? findings = null;
        try
        {
            foreach (ValueMatch match in _regex.EnumerateMatches(composed.Text))
            {
                if (match.Length > 0)
                {
                    (findings ??= []).Add(CustomFinding.Create(segment, composed, match.Index, match.Length, _ruleId));
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // Matches found before the limit are kept: redacting too much is safer than too little.
            Interlocked.Increment(ref _timedOutSegments);
        }

        return findings ?? [];
    }
}
