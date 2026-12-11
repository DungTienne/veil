using System.Collections.Concurrent;

namespace Veil.Core.Detection;

/// <summary>
/// Tells whether a column header contains the header text of a rule: as whole words, ignoring letter case, with
/// diacritics significant and composed or decomposed Unicode treated the same. Results are cached by header text
/// because a header is asked about once per cell of its column; instances are thread-safe.
/// </summary>
internal sealed class HeaderMatcher
{
    // A sheet has few distinct headers; the cap only protects against a pathological file.
    private const int MaxCachedHeaders = 4096;

    private readonly LiteralSetRegex? _matcher;
    private readonly ConcurrentDictionary<string, bool> _cache = new(StringComparer.Ordinal);

    /// <summary>Creates the matcher.</summary>
    /// <param name="headerText">The text a header must contain. A blank text yields a matcher that matches nothing.</param>
    public HeaderMatcher(string? headerText)
    {
        List<string> literals = LiteralSetRegex.Clean([headerText], stripTrailingColon: false, ignoreCase: true);
        _matcher = literals.Count == 0 ? null : new LiteralSetRegex(literals, ignoreCase: true, wholeWord: true);
    }

    /// <summary>Tells whether a header contains the rule text.</summary>
    /// <param name="header">The header text of a column.</param>
    public bool IsMatch(string header)
    {
        if (_matcher is null || header.Length == 0)
        {
            return false;
        }

        if (_cache.TryGetValue(header, out bool cached))
        {
            return cached;
        }

        bool match = _matcher.IsMatch(ComposedText.From(header).Text);
        if (_cache.Count < MaxCachedHeaders)
        {
            _cache.TryAdd(header, match);
        }

        return match;
    }
}
