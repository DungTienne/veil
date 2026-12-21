using Veil.Core.Documents;
using Veil.Core.Documents.PlainText;
using Veil.Core.Model;
using Veil.Core.Redaction;
using Veil.Core.Restoration;

namespace Veil.Core.Pipeline;

/// <summary>
/// Cleans pasted text (F18): scans it line by line, replaces every finding and reports what was done.
/// One instance serves one paste-text session: pseudonyms stay the same across calls until <see cref="Reset"/>.
/// The mapping lives in memory only. Not thread-safe.
/// </summary>
public sealed class TextCleaner
{
    // A pasted text is a single document; the id is the same as the one of DocumentSource.FromText.
    private static readonly string _documentId = DocumentSource.FromText(string.Empty).DocumentId;

    private readonly Random? _random;
    private Scanner _scanner;
    private EditBuilder _editBuilder;
    private PseudonymMap _map;

    /// <summary>Creates a cleaner for a profile.</summary>
    /// <param name="profile">The rules and allowlist to apply.</param>
    /// <param name="random">Source of randomness for fake values; tests pass a seeded instance.</param>
    /// <param name="forcePseudonyms">See <see cref="ForcePseudonyms"/>.</param>
    public TextCleaner(Profile profile, Random? random = null, bool forcePseudonyms = false)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _random = random;
        _scanner = new Scanner(profile);
        _editBuilder = new EditBuilder(profile);
        _map = new PseudonymMap(random);
        ForcePseudonyms = forcePseudonyms;
    }

    /// <summary>
    /// Gets or sets a value indicating whether every finding is replaced with a numbered pseudonym (<c>[SĐT_001]</c>), whatever
    /// method its rule says, so that the answer of an AI can be restored (plan 24, F19). The label is the one the pseudonym
    /// method would use (the label of the rule, then the default label of the kind), the same as a restorable export. It can be
    /// changed during a session; the next <see cref="Clean"/> uses the new value and the pseudonyms made so far are kept.
    /// </summary>
    public bool ForcePseudonyms { get; set; }

    /// <summary>Cleans a text. Line breaks are kept; blank lines are not scanned.</summary>
    /// <param name="text">The text to clean.</param>
    /// <param name="ct">Cancels the scan. Nothing is added to the pseudonym map when it is cancelled.</param>
    /// <returns>The cleaned text and a summary that never contains the original values.</returns>
    public TextCleanResult Clean(string text, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(text);

        int[] timeoutSnapshot = _scanner.SnapshotTimeouts();
        Func<string, bool> isGenerated = _map.IsGenerated;
        var findings = new List<Finding>();
        var allowed = new List<Finding>();
        foreach (LineSpan line in PlainTextDocument.Lines(text))
        {
            ct.ThrowIfCancellationRequested();
            if (line.Length == 0)
            {
                continue;
            }

            var segment = new TextSegment(new TextLocation(_documentId, line.Index), text.Substring(line.Start, line.Length));
            SegmentScan scan = _scanner.Scan(segment, isGenerated);
            findings.AddRange(scan.Findings);
            allowed.AddRange(scan.Allowed);
        }

        // Replacements are assigned only after the whole scan, in line then position order, so that numbering is
        // deterministic and a cancelled call leaves the session map untouched.
        bool forcePseudonyms = ForcePseudonyms;
        var edits = new List<TextEdit>(findings.Count);
        var counts = new Dictionary<FindingKind, int>();
        foreach (Finding finding in findings)
        {
            edits.Add(forcePseudonyms ? _editBuilder.BuildPseudonym(finding, _map) : _editBuilder.Build(finding, _map));
            counts[finding.Kind] = counts.GetValueOrDefault(finding.Kind) + 1;
        }

        var spans = new List<OutputSpan>(edits.Count);
        string cleaned = PlainTextDocument.Apply(text, edits, spans);
        var replacements = new List<CleanedSpan>(spans.Count);
        foreach (OutputSpan span in spans)
        {
            Finding finding = findings[span.EditIndex];
            replacements.Add(new CleanedSpan(span.Start, span.Length, finding.Kind, finding.RuleId, finding.Confidence));
        }

        return new TextCleanResult(
            cleaned,
            replacements,
            counts,
            allowed,
            _scanner.InvalidRules,
            _scanner.TimedOutRuleIdsSince(timeoutSnapshot));
    }

    /// <summary>Takes a snapshot of the pseudonyms made so far, to restore them in an answer pasted back (F19).</summary>
    /// <returns>A lookup that holds the original values; it is not updated by later calls to <see cref="Clean"/>.</returns>
    public PseudonymLookup CreatePseudonymLookup() => PseudonymLookup.From(_map);

    /// <summary>Forgets every pseudonym and fake value so numbering starts again ("start over").</summary>
    public void Reset() => _map = new PseudonymMap(_random);

    /// <summary>Switches to another profile and keeps the pseudonyms of the session.</summary>
    /// <param name="profile">The new rules and allowlist.</param>
    public void UpdateProfile(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _scanner = new Scanner(profile);
        _editBuilder = new EditBuilder(profile);
    }
}
