using System.Diagnostics.CodeAnalysis;
using Veil.Core.Detection;
using Veil.Core.Model;
using Veil.Core.Restoration;

namespace Veil.Core.Redaction;

/// <summary>
/// Keeps replacements consistent across a job: the same value (compared after normalization, so
/// <c>0912 345 678</c> and <c>+84912345678</c> are one value) always gets the same pseudonym or the same fake value.
/// It also remembers everything it generated, so the verification scan can skip those values.
/// <para>
/// Not thread-safe. Assign replacements after scanning, on one thread, in file then position order (ADR-007),
/// so that numbering is deterministic. The map never prints the values it holds.
/// </para>
/// </summary>
public sealed class PseudonymMap
{
    // Fake values are random; give up on uniqueness after this many tries instead of looping forever
    // (for example a custom value with one digit has only ten possible fakes).
    private const int MaxFakeAttempts = 64;

    private readonly Random _random;
    private readonly Dictionary<(string Label, string Key), string> _pseudonyms = [];
    private readonly Dictionary<string, int> _counters = new(StringComparer.Ordinal);
    private readonly Dictionary<(FindingKind Kind, string Key), string> _fakes = [];
    private readonly HashSet<string> _generated = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RecoveryEntry> _recovery = new(StringComparer.Ordinal);

    // The pseudonyms whose recorded spelling comes from a whole numeric or date cell (no text spelling was seen yet).
    private readonly HashSet<string> _spelledByCell = new(StringComparer.Ordinal);

    /// <summary>Creates an empty map.</summary>
    /// <param name="random">Source of randomness for fake values; tests pass a seeded instance. Defaults to a new randomly seeded one.</param>
    public PseudonymMap(Random? random = null)
    {
        _random = random ?? new Random();
    }

    /// <summary>Gets the numbered pseudonym of a value, such as <c>[SĐT_001]</c>. Numbering is per label, starts at 1 and follows call order.</summary>
    /// <param name="label">The label in front of the number.</param>
    /// <param name="finding">The finding whose value is replaced.</param>
    /// <returns>The pseudonym; the same normalized value with the same label always gives the same text.</returns>
    public string GetPseudonym(string label, Finding finding)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        ArgumentNullException.ThrowIfNull(finding);

        var key = (label, ValueKey.For(finding.Kind, finding.Value));
        if (_pseudonyms.TryGetValue(key, out string? existing))
        {
            RememberSpelling(existing, finding);
            return existing;
        }

        _counters.TryGetValue(label, out int number);
        number++;
        _counters[label] = number;

        // D3 pads to 3 digits; larger numbers simply get longer (_1000).
        string pseudonym = $"[{label}_{number:D3}]";
        _pseudonyms[key] = pseudonym;
        _generated.Add(pseudonym);

        _recovery[pseudonym] = new RecoveryEntry(finding.Value, finding.Cell);
        if (finding.Cell is not null)
        {
            _spelledByCell.Add(pseudonym);
        }

        return pseudonym;
    }

    // How a pseudonym is spelled again when it is restored (plan 24, decision 13): the first finding that is not a whole numeric or
    // date cell fixes the spelling, because a cell lost what the text kept (a leading zero, the separators). A value that only
    // occurs in such cells keeps the spelling of the first of them. The cell of the first such finding is kept besides, so a
    // cell of the AI file that holds just the code goes back as a number or a date. Numbering is not touched.
    private void RememberSpelling(string pseudonym, Finding finding)
    {
        RecoveryEntry entry = _recovery[pseudonym];
        bool spelledByCell = _spelledByCell.Contains(pseudonym);
        if (finding.Cell is null)
        {
            if (spelledByCell)
            {
                _recovery[pseudonym] = entry with { Original = finding.Value };
                _spelledByCell.Remove(pseudonym);
            }
        }
        else if (entry.Cell is null)
        {
            _recovery[pseudonym] = entry with { Cell = finding.Cell };
        }
    }

    /// <summary>
    /// Gets what a pseudonym of this map replaced: the original text of the first finding that got it and was not a whole numeric
    /// or date cell of a workbook (or of the first finding when all were such cells), and the value of the first such cell.
    /// </summary>
    /// <param name="pseudonym">The pseudonym as returned by <see cref="GetPseudonym"/>, with brackets.</param>
    /// <param name="entry">The entry when the pseudonym was made by this map.</param>
    /// <returns><see langword="true"/> when this map made the pseudonym.</returns>
    public bool TryGetRecoveryEntry(string pseudonym, [NotNullWhen(true)] out RecoveryEntry? entry)
    {
        ArgumentNullException.ThrowIfNull(pseudonym);
        return _recovery.TryGetValue(pseudonym, out entry);
    }

    /// <summary>
    /// Copies every pseudonym of this map with what it replaced, for a restore of text that was cleaned in this session (F19).
    /// Later calls to <see cref="GetPseudonym"/> do not change the copy. The copy holds original values and is never printed.
    /// </summary>
    /// <returns>Pseudonym (with brackets) to its recovery entry.</returns>
    public IReadOnlyDictionary<string, RecoveryEntry> SnapshotRecoveryEntries() =>
        new Dictionary<string, RecoveryEntry>(_recovery, StringComparer.Ordinal);

    /// <summary>
    /// Gets a realistic fake value with the same layout as the original. It is generated once per distinct value
    /// and reused, and it differs from the original and from every other value generated by this map.
    /// </summary>
    /// <param name="finding">The finding whose value is replaced.</param>
    /// <returns>The fake value.</returns>
    public string GetFake(Finding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);

        var key = (finding.Kind, ValueKey.For(finding.Kind, finding.Value));
        if (_fakes.TryGetValue(key, out string? existing))
        {
            return existing;
        }

        string candidate = finding.Value;
        for (int attempt = 0; attempt < MaxFakeAttempts; attempt++)
        {
            candidate = FakeValueGenerator.Generate(finding.Kind, finding.Value, _random);
            if (!string.Equals(candidate, finding.Value, StringComparison.Ordinal) && !_generated.Contains(candidate))
            {
                break;
            }
        }

        _fakes[key] = candidate;

        // A value without letters or digits cannot be changed. Never record it as generated: it is the
        // original, and the verification scan must still be able to find it.
        if (!string.Equals(candidate, finding.Value, StringComparison.Ordinal))
        {
            _generated.Add(candidate);
        }

        return candidate;
    }

    /// <summary>Checks whether a text was generated by this map (a pseudonym or a fake value).</summary>
    /// <param name="text">The text to check, compared exactly.</param>
    /// <returns><see langword="true"/> when this map produced the text.</returns>
    public bool IsGenerated(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return _generated.Contains(text);
    }
}
