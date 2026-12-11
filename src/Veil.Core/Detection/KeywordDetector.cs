using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds the keywords of a <see cref="KeywordRule"/>. Diacritics are significant. Whitespace inside a keyword
/// matches any run of whitespace. When keywords overlap, the longer one wins.
/// </summary>
public sealed class KeywordDetector : IDetector
{
    private readonly string _ruleId;
    private readonly LiteralSetRegex? _matcher;

    /// <summary>Creates the detector. A rule without usable keywords yields a detector that finds nothing.</summary>
    /// <param name="rule">The keyword rule.</param>
    public KeywordDetector(KeywordRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        _ruleId = rule.Id;
        List<string> keywords = LiteralSetRegex.Clean(rule.Values, stripTrailingColon: false, ignoreCase: !rule.CaseSensitive);
        _matcher = keywords.Count == 0 ? null : new LiteralSetRegex(keywords, ignoreCase: !rule.CaseSensitive, rule.WholeWord);
    }

    /// <inheritdoc />
    public IEnumerable<Finding> Detect(TextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        if (_matcher is null || segment.Text.Length == 0)
        {
            return [];
        }

        ComposedText composed = ComposedText.From(segment.Text);
        List<(int Start, int Length)>? matches = _matcher.FindMatches(composed.Text);
        if (matches is null)
        {
            return [];
        }

        var findings = new List<Finding>(matches.Count);
        foreach ((int start, int length) in matches)
        {
            findings.Add(CustomFinding.Create(segment, composed, start, length, _ruleId));
        }

        return findings;
    }
}
