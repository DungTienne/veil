using Veil.Core.Documents.PlainText;
using Veil.Core.Model;
using Veil.Core.Pipeline;

namespace Veil.Core.Detection;

/// <summary>
/// Tries a single user-defined rule on a sample text so the rule editor can highlight what it would match. Runs the
/// same detector, regex time limit, line splitting and overlap rules as a real scan, but never touches the rest of the
/// profile. Nothing is logged and the text is never kept.
/// </summary>
public static class RulePreview
{
    // A pasted sample is a single document; the id only has to be stable.
    private const string DocumentId = "preview";

    /// <summary>Finds what one rule matches in a text.</summary>
    /// <param name="rule">
    /// The rule to try. Only <see cref="KeywordRule"/>, <see cref="PatternRule"/> and <see cref="LabelRule"/> are
    /// previewed (they work on plain text); column, row condition and built-in rules give an empty result because they
    /// need a table with a header row. The rule is tried even when it is disabled.
    /// </param>
    /// <param name="text">The sample text; may contain <c>\r\n</c>, <c>\n</c> or <c>\r</c> line breaks.</param>
    /// <param name="ct">Cancels the preview.</param>
    /// <returns>
    /// The matches with offsets in <paramref name="text"/>. An invalid rule gives no matches and the reason in
    /// <see cref="RulePreviewResult.Error"/>.
    /// </returns>
    public static RulePreviewResult Find(Rule rule, string text, CancellationToken ct = default) => Find(rule, text, null, ct);

    /// <summary>Finds what one rule matches in a text, with another time limit for user-written regexes (used by tests).</summary>
    /// <param name="rule">The rule to try; see <see cref="Find(Rule, string, CancellationToken)"/>.</param>
    /// <param name="text">The sample text.</param>
    /// <param name="regexTimeout">Per-line time limit of a user-written regex.</param>
    /// <param name="ct">Cancels the preview.</param>
    /// <returns>The matches, the time-out flag and the rule error.</returns>
    public static RulePreviewResult Find(Rule rule, string text, TimeSpan? regexTimeout, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(text);

        if (rule is not (KeywordRule or PatternRule or LabelRule))
        {
            return RulePreviewResult.Empty();
        }

        CustomRuleError error = CustomRuleValidator.Validate(rule);
        if (error != CustomRuleError.None)
        {
            return RulePreviewResult.Empty(error);
        }

        if (text.Length == 0)
        {
            return RulePreviewResult.Empty();
        }

        // The detector set skips disabled rules, but a rule being edited may still be switched off.
        CustomRuleDetectorSet set = CustomRuleDetectors.Create([rule with { Enabled = true }], regexTimeout);
        if (set.Detectors.Count == 0)
        {
            return RulePreviewResult.Empty();
        }

        IDetector detector = set.Detectors[0];
        var ruleOrder = new Dictionary<string, int>(StringComparer.Ordinal) { [rule.Id] = 0 };
        var matches = new List<PreviewMatch>();
        foreach (LineSpan line in PlainTextDocument.Lines(text))
        {
            ct.ThrowIfCancellationRequested();
            if (line.Length == 0)
            {
                continue;
            }

            string lineText = text.Substring(line.Start, line.Length);
            var segment = new TextSegment(new TextLocation(DocumentId, line.Index), lineText);
            List<Finding> findings = [.. detector.Detect(segment)];

            // Same overlap handling as Scanner, so the highlight equals what a scan would redact.
            foreach (Finding finding in OverlapResolver.Resolve(lineText, findings, ruleOrder))
            {
                matches.Add(new PreviewMatch(line.Start + finding.Start, finding.Length));
            }
        }

        bool timedOut = detector is PatternDetector { TimedOutSegments: > 0 };
        return new RulePreviewResult(matches, timedOut, CustomRuleError.None);
    }
}
