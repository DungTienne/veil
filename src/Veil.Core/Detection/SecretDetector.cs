using System.Buffers;
using System.Collections.Frozen;
using System.Text;
using System.Text.RegularExpressions;
using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds technical secrets (all High):
/// <list type="number">
/// <item>API keys with a well-known prefix (AWS, GitHub, Google, Slack, OpenAI/Anthropic, Stripe), as whole tokens.</item>
/// <item>JWTs, the token after <c>Bearer</c>, and PEM private keys (a whole block, or the header line when the block is split over segments).</item>
/// <item>The value after a label such as "mật khẩu", "password", "pwd", "OTP", "mã PIN", "api key", "secret" or "token", including
/// <c>Password=...;</c> inside a connection string. Labels ignore case and diacritics and must be whole words. The labels "mật khẩu", "mk",
/// "password", "passwd", "pwd", "otp", "mã otp" and "mã pin" may be followed by a separator (<c>:</c>, <c>=</c>, <c>-</c>, <c>–</c>) or by spaces only;
/// the generic labels "pass", "pin", "secret", "token", "api key" and "client secret" need <c>:</c> or <c>=</c>. A value written after spaces only must
/// look like a secret (a digit, a symbol, or mixed case; no Vietnamese letters), so prose such as "mật khẩu phải có 8 ký tự" is left alone.</item>
/// <item>The password of a URL (<c>scheme://user:password@host</c>); the user name stays.</item>
/// </list>
/// A value after a label runs to the first white space, <c>;</c> or <c>,</c> (to the closing quote when quoted, which may contain spaces), so a
/// password with spaces is only found when quoted. Only the value is reported, never the label.
/// </summary>
public sealed partial class SecretDetector : IDetector
{
    private const int MinLength = 5;
    private const int MinValueLength = 4;
    private const int MinBearerTokenLength = 16;
    private const int FoldTableLength = 0x2000;
    private const int MinPemBodyLine = 16;

    // Cheap pre-filters: most segments contain none of these, and then nothing else is done (no allocation).
    private static readonly SearchValues<string> _tokenAnchors = SearchValues.Create(
        ["AKIA", "ASIA", "ghp_", "gho_", "ghu_", "ghs_", "ghr_", "github_pat_", "AIza", "xox", "sk-", "sk_", "rk_", "eyJ", "-----", "://"],
        StringComparison.Ordinal);

    private static readonly SearchValues<string> _wordAnchors = SearchValues.Create(
        ["pass", "pwd", "otp", "pin", "secret", "token", "api", "mk", "khau", "khẩu", "bearer"],
        StringComparison.OrdinalIgnoreCase);

    private static readonly char[] _foldTable = BuildFoldTable();

    // Values that say "there is no secret here". Compared ignoring case, after diacritics are folded.
    private static readonly FrozenSet<string> _placeholderWords = new[]
    {
        "trong", "khong", "chua", "none", "null", "nil", "n/a", "na", "empty", "required", "hidden", "tbd", "unknown", "undefined", "optional", "bearer",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    // A placeholder made only of these ("****", "xxxx", "....", "----") hides nothing.
    private const string PlaceholderChars = "*xX#.•_·-";

    // Prefixed API keys. Case sensitive, whole tokens (not part of a longer chain of letters, digits, '_' or '-').
    [GeneratedRegex(
        @"(?<![A-Za-z0-9_\-])(?:(?:AKIA|ASIA)[A-Z0-9]{16}|gh[pousr]_[A-Za-z0-9]{36,255}|github_pat_[A-Za-z0-9_]{22,255}|AIza[A-Za-z0-9_\-]{35}"
        + @"|xox[abprs]-[A-Za-z0-9\-]{10,}|sk-[A-Za-z0-9_\-]{20,}|[sr]k_(?:live|test)_[A-Za-z0-9]{16,})(?![A-Za-z0-9_\-])",
        RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();

    [GeneratedRegex(
        @"(?<![A-Za-z0-9_\-.])eyJ[A-Za-z0-9_\-]{5,}\.[A-Za-z0-9_\-]{5,}\.[A-Za-z0-9_\-]{5,}(?![A-Za-z0-9_\-])",
        RegexOptions.CultureInvariant)]
    private static partial Regex JwtPattern();

    [GeneratedRegex(@"(?<![A-Za-z0-9])bearer[ \t\u00A0]+(?<token>[A-Za-z0-9._~+/=\-]{16,})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerPattern();

    // A whole block, else only the BEGIN line, else only the END line (the lazy body never leaves the segment).
    [GeneratedRegex(
        @"(?<block>-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*?-----END [A-Z ]*PRIVATE KEY-----)|(?<begin>-----BEGIN [A-Z ]*PRIVATE KEY-----)|(?<end>-----END [A-Z ]*PRIVATE KEY-----)",
        RegexOptions.CultureInvariant)]
    private static partial Regex PemPattern();

    // scheme://user:password@host; the user may be empty (redis://:password@host).
    [GeneratedRegex(@"(?<![A-Za-z0-9+.\-])[A-Za-z][A-Za-z0-9+.\-]*://[^\s:/@?#]*:(?<password>[^\s@/?#]+)@", RegexOptions.CultureInvariant)]
    private static partial Regex UrlPattern();

    // Labels, matched on text with diacritics folded away (so "mật khẩu" is "mat khau"). The first group may stand before a space-only value.
    [GeneratedRegex(
        @"(?<![\p{L}\p{N}])(?:(?<lax>mat[ \t\u00A0]+khau|mk|passwd|password|pwd|otp|ma[ \t\u00A0]+(?:otp|pin))"
        + @"|(?<strict>pass|pin|secret(?:[ _\-]?key)?|client[ _\-]?secret|token|access[ _\-]?token|api[ _\-]?key))(?![\p{L}\p{N}])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LabelPattern();

    private readonly BuiltInRule _rule;

    /// <summary>Creates the detector for a secret rule.</summary>
    /// <param name="rule">The rule that switches this detector on; its <see cref="BuiltInRule.Kind"/> must be <see cref="FindingKind.Secret"/>.</param>
    public SecretDetector(BuiltInRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != FindingKind.Secret)
        {
            throw new ArgumentException("The rule must be a secret rule.", nameof(rule));
        }

        _rule = rule;
    }

    /// <inheritdoc />
    public IEnumerable<Finding> Detect(TextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        string text = segment.Text;
        if (text.Length < MinLength)
        {
            return [];
        }

        ReadOnlySpan<char> span = text;
        bool hasToken = span.IndexOfAny(_tokenAnchors) >= 0;

        // Loose combining marks mean text that is not composed: "mật khẩu" may then contain none of the anchors.
        bool hasWord = HasLabelAnchor(span) || span.IndexOfAnyInRange('\u0300', '\u036F') >= 0;
        if (!hasToken && !hasWord)
        {
            return [];
        }

        List<Candidate>? candidates = null;
        if (hasToken)
        {
            AddPrefixedTokens(text, ref candidates);
        }

        if (hasWord)
        {
            AddBearerTokens(text, ref candidates);
            AddLabelValues(text, ref candidates);
        }

        return candidates is null ? [] : ToFindings(segment, candidates);
    }

    // A label and the word "bearer" are whole words, so an anchor in the middle of a word ("bypass", "compass", "capital") is no reason to look further.
    private static bool HasLabelAnchor(ReadOnlySpan<char> span)
    {
        int offset = 0;
        while (true)
        {
            int hit = span[offset..].IndexOfAny(_wordAnchors);
            if (hit < 0)
            {
                return false;
            }

            int position = offset + hit;
            if (position == 0 || !char.IsLetterOrDigit(span[position - 1]))
            {
                return true;
            }

            offset = position + 1;
        }
    }
    private List<Finding> ToFindings(TextSegment segment, List<Candidate> candidates)
    {
        // Longest first at the same start, then keep what does not overlap what was kept. A value found twice (for example a JWT after
        // "token:") keeps one finding with both pieces of evidence.
        candidates.Sort(static (a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : b.Length.CompareTo(a.Length));
        List<Finding> findings = new(candidates.Count);
        int keptEnd = 0;
        Candidate last = default;
        foreach (Candidate candidate in candidates)
        {
            if (findings.Count > 0 && candidate.Start < keptEnd)
            {
                if (candidate.Start == last.Start && candidate.Length == last.Length)
                {
                    last = last with { Evidence = last.Evidence | candidate.Evidence };
                    findings[^1] = Create(segment, last);
                }

                continue;
            }

            last = candidate;
            keptEnd = candidate.Start + candidate.Length;
            findings.Add(Create(segment, candidate));
        }

        return findings;
    }

    private Finding Create(TextSegment segment, Candidate candidate) =>
        new(
            segment.Location,
            candidate.Start,
            candidate.Length,
            FindingKind.Secret,
            segment.Text.Substring(candidate.Start, candidate.Length),
            Confidence.High,
            _rule.Id)
        {
            Evidence = candidate.Evidence,
        };

    // ---- Prefixed keys, JWT, PEM, URL password ----

    private static void AddPrefixedTokens(string text, ref List<Candidate>? candidates)
    {
        foreach (ValueMatch match in KeyPattern().EnumerateMatches(text))
        {
            if (!IsPlausibleKey(text.AsSpan(match.Index, match.Length)))
            {
                continue;
            }

            (candidates ??= []).Add(new Candidate(match.Index, match.Length, FindingEvidence.Format));
        }

        ReadOnlySpan<char> span = text;
        if (span.Contains("eyJ", StringComparison.Ordinal))
        {
            foreach (ValueMatch match in JwtPattern().EnumerateMatches(text))
            {
                (candidates ??= []).Add(new Candidate(match.Index, match.Length, FindingEvidence.Format));
            }
        }

        if (span.Contains("-----", StringComparison.Ordinal))
        {
            AddPrivateKeys(text, ref candidates);
        }

        if (span.Contains("://", StringComparison.Ordinal))
        {
            AddUrlPasswords(text, ref candidates);
        }
    }

    // "sk-" is also the start of ordinary hyphenated words ("sk-learn-pipeline-something"); a real key always has a digit or a capital.
    private static bool IsPlausibleKey(ReadOnlySpan<char> key) =>
        !key.StartsWith("sk-", StringComparison.Ordinal) || key.ContainsAnyInRange('0', '9') || key.ContainsAnyInRange('A', 'Z');

    private static void AddPrivateKeys(string text, ref List<Candidate>? candidates)
    {
        foreach (Match match in PemPattern().Matches(text))
        {
            int start = match.Index;
            int end = match.Index + match.Length;
            if (match.Groups["begin"].Success)
            {
                end = ExtendOverBase64Lines(text, end);
            }

            (candidates ??= []).Add(new Candidate(start, end - start, FindingEvidence.Format));
        }
    }

    // After a BEGIN line that is not followed by an END line in the same segment: also take the base64 lines that follow it directly.
    private static int ExtendOverBase64Lines(string text, int position)
    {
        int end = position;
        int cursor = position;
        while (cursor < text.Length)
        {
            // Step over the line break (and indentation) that ends the previous line.
            int lineStart = cursor;
            while (lineStart < text.Length && text[lineStart] is '\r' or '\n' or ' ' or '\t')
            {
                lineStart++;
            }

            int lineEnd = lineStart;
            while (lineEnd < text.Length && text[lineEnd] is not ('\r' or '\n'))
            {
                lineEnd++;
            }

            int trimmedEnd = lineEnd;
            while (trimmedEnd > lineStart && text[trimmedEnd - 1] is ' ' or '\t')
            {
                trimmedEnd--;
            }

            if (trimmedEnd - lineStart < MinPemBodyLine || !IsBase64Line(text.AsSpan(lineStart, trimmedEnd - lineStart)))
            {
                break;
            }

            end = trimmedEnd;
            cursor = lineEnd;
        }

        return end;
    }

    private static bool IsBase64Line(ReadOnlySpan<char> line)
    {
        foreach (char ch in line)
        {
            if (!(char.IsAsciiLetterOrDigit(ch) || ch is '+' or '/' or '='))
            {
                return false;
            }
        }

        return true;
    }

    private static void AddUrlPasswords(string text, ref List<Candidate>? candidates)
    {
        foreach (Match match in UrlPattern().Matches(text))
        {
            Group password = match.Groups["password"];
            if (IsPlaceholder(password.ValueSpan))
            {
                continue;
            }

            (candidates ??= []).Add(new Candidate(password.Index, password.Length, FindingEvidence.Format));
        }
    }

    // ---- Bearer ----

    private static void AddBearerTokens(string text, ref List<Candidate>? candidates)
    {
        if (!text.AsSpan().Contains("bearer", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        foreach (Match match in BearerPattern().Matches(text))
        {
            Group group = match.Groups["token"];
            int length = group.Length;
            while (length > 0 && group.ValueSpan[length - 1] == '.')
            {
                length--;
            }

            ReadOnlySpan<char> token = group.ValueSpan[..length];

            // Ordinary long words ("bearer representatives") are not tokens: a token has a digit or mixes upper and lower case.
            if (length < MinBearerTokenLength || !(token.ContainsAnyInRange('0', '9') || HasUpperAndLower(token)))
            {
                continue;
            }

            (candidates ??= []).Add(new Candidate(group.Index, length, FindingEvidence.Format));
        }
    }

    // ---- Value after a label ----

    private static void AddLabelValues(string original, ref List<Candidate>? candidates)
    {
        ComposedText composed = ComposedText.From(original);
        string text = composed.Text;
        bool ascii = composed.IsIdentity && Ascii.IsValid(text);

        // The labels are matched ignoring case; for text with diacritics they are matched on a copy that has them folded away
        // and has the same length, so every offset is valid in both.
        string folded = ascii ? text : FoldKeepingLength(text);
        int consumedEnd = 0;
        for (Match label = LabelPattern().Match(folded); label.Success; label = label.NextMatch())
        {
            // A label inside the value of the previous label is part of that value.
            if (label.Index < consumedEnd)
            {
                continue;
            }

            bool lax = label.Groups["lax"].Success;
            if (!TryParseSeparator(text, label.Index + label.Length, lax, out int valueStart, out bool spaceOnly))
            {
                continue;
            }

            (int start, int end) = FindValue(text, valueStart);
            consumedEnd = Math.Max(consumedEnd, end);
            int length = end - start;
            if (length < MinValueLength)
            {
                continue;
            }

            ReadOnlySpan<char> value = text.AsSpan(start, length);
            if (IsPlaceholder(folded.AsSpan(start, length)) || IsWordLike(value) || (spaceOnly && !LooksLikeSecret(value)))
            {
                continue;
            }

            (int originalStart, int originalLength) = composed.MapSpan(start, length);
            (candidates ??= []).Add(new Candidate(originalStart, originalLength, FindingEvidence.ContextKeyword));
        }
    }

    // Reads what stands between the label and the value. Explicit separators are ':' and '=' (also after a quote that closes a JSON key),
    // and, for the labels that allow it, a dash with spaces around it or spaces alone.
    private static bool TryParseSeparator(string text, int position, bool lax, out int valueStart, out bool spaceOnly)
    {
        valueStart = position;
        spaceOnly = false;
        int p = position;
        bool keyQuote = p < text.Length && IsQuote(text[p]);
        if (keyQuote)
        {
            p++;
        }

        int afterQuote = p;
        while (p < text.Length && IsBlank(text[p]))
        {
            p++;
        }

        bool spaces = p > afterQuote;
        if (p >= text.Length)
        {
            return false;
        }

        if (text[p] is ':' or '=')
        {
            p++;
        }
        else if (lax && spaces && !keyQuote && text[p] is '-' or '–' && p + 1 < text.Length && IsBlank(text[p + 1]))
        {
            p++;
        }
        else if (lax && spaces && !keyQuote)
        {
            spaceOnly = true;
            valueStart = p;
            return true;
        }
        else
        {
            return false;
        }

        while (p < text.Length && IsBlank(text[p]))
        {
            p++;
        }

        valueStart = p;
        return true;
    }

    // The value runs to the closing quote when it starts with a quote, else to the first white space, ';' or ','.
    private static (int Start, int End) FindValue(string text, int start)
    {
        if (start < text.Length && IsQuote(text[start]))
        {
            int close = text.IndexOf(ClosingQuote(text[start]), start + 1);
            if (close > start + 1)
            {
                return (start + 1, close);
            }

            // No closing quote (or nothing inside): read it as an ordinary value that happens to start with a quote mark.
            start++;
        }

        // A bracketed placeholder may contain spaces ("<your password>"): read it whole so that it is recognised as a placeholder.
        if (start < text.Length && text[start] is '<' or '{' or '[' or '(')
        {
            int close = text.IndexOf(text[start] switch { '<' => '>', '{' => '}', '[' => ']', _ => ')' }, start + 1);
            if (close > start + 1 && (close + 1 == text.Length || char.IsWhiteSpace(text[close + 1]) || text[close + 1] is ';' or ','))
            {
                return (start, close + 1);
            }
        }

        int end = start;
        while (end < text.Length && !char.IsWhiteSpace(text[end]) && text[end] is not (';' or ','))
        {
            end++;
        }

        return (start, TrimTrailing(text, start, end));
    }

    // Drops what closes the sentence or the quote around the value: '.', quote marks, and a bracket that has no opening one inside the value.
    private static int TrimTrailing(string text, int start, int end)
    {
        while (end > start)
        {
            char last = text[end - 1];
            bool drop = last == '.' || IsQuote(last)
                || (last == ')' && text.AsSpan(start, end - start).IndexOf('(') < 0)
                || (last == ']' && text.AsSpan(start, end - start).IndexOf('[') < 0)
                || (last == '}' && text.AsSpan(start, end - start).IndexOf('{') < 0);
            if (!drop)
            {
                break;
            }

            end--;
        }

        return end;
    }

    private static bool IsBlank(char ch) => ch is ' ' or '\t' or '\u00A0';

    private static bool IsQuote(char ch) => ch is '"' or '\'' or '`' or '“' or '”' or '‘' or '’';

    private static char ClosingQuote(char opening) => opening switch
    {
        '“' => '”',
        '‘' => '’',
        _ => opening,
    };

    // "***", "xxx", "<password>", "{password}", "${DB_PASS}", "(trống)", "không có" and similar say that no secret is written here.
    private static bool IsPlaceholder(ReadOnlySpan<char> value)
    {
        if (value.IsEmpty)
        {
            return true;
        }

        if (value.IndexOfAnyExcept(PlaceholderChars.AsSpan()) < 0)
        {
            return true;
        }

        char first = value[0];
        char last = value[^1];
        if ((first == '<' && last == '>') || (first == '{' && last == '}') || (first == '[' && last == ']') || (first == '(' && last == ')')
            || (first == '%' && last == '%'))
        {
            return true;
        }

        if (value.StartsWith("${", StringComparison.Ordinal) || value.StartsWith("{{", StringComparison.Ordinal))
        {
            return true;
        }

        var lookup = _placeholderWords.GetAlternateLookup<ReadOnlySpan<char>>();
        return lookup.Contains(value) || (value.Contains(' ') && IsPlaceholderPhrase(value));
    }

    // "không có", "chưa có", "n/a": the first word says it. Used for quoted values, which may contain spaces.
    private static bool IsPlaceholderPhrase(ReadOnlySpan<char> value)
    {
        int space = value.IndexOf(' ');
        var lookup = _placeholderWords.GetAlternateLookup<ReadOnlySpan<char>>();
        return lookup.Contains(value[..space]);
    }

    // A word of Vietnamese ("chưa có", "tạm thời") is prose, not a password: only letters and spaces, with at least one accented letter.
    private static bool IsWordLike(ReadOnlySpan<char> value)
    {
        bool accented = false;
        foreach (char ch in value)
        {
            if (!(char.IsLetter(ch) || ch is ' ' or '-'))
            {
                return false;
            }

            accented |= ch > '\u007F';
        }

        return accented;
    }

    // For a value after spaces only. Demands what makes a string look like a secret rather than a word of prose.
    private static bool LooksLikeSecret(ReadOnlySpan<char> value)
    {
        bool symbolOrDigit = false;
        foreach (char ch in value)
        {
            if (ch > '\u007F')
            {
                return false;
            }

            symbolOrDigit |= !char.IsAsciiLetter(ch);
        }

        // A capital after the first letter beside lower case ("aBcd") counts too; a capitalised word ("Phai") does not.
        return symbolOrDigit || (value[1..].IndexOfAnyInRange('A', 'Z') >= 0 && value.IndexOfAnyInRange('a', 'z') >= 0);
    }

    private static bool HasUpperAndLower(ReadOnlySpan<char> value) =>
        value.IndexOfAnyInRange('A', 'Z') >= 0 && value.IndexOfAnyInRange('a', 'z') >= 0;

    // Lower case with diacritics removed, one char per char (unlike TextNormalizer.Fold), so offsets stay valid.
    private static string FoldKeepingLength(string text) =>
        string.Create(text.Length, text, static (buffer, source) =>
        {
            for (int i = 0; i < source.Length; i++)
            {
                char ch = source[i];
                buffer[i] = ch < FoldTableLength ? _foldTable[ch] : FoldChar(ch);
            }
        });

    // Folding a char needs a Unicode normalization; the chars of Latin text (up to U+1FFF, which includes all Vietnamese letters) are
    // folded once into a table.
    private static char[] BuildFoldTable()
    {
        var table = new char[FoldTableLength];
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = FoldChar((char)i);
        }

        return table;
    }

    private static char FoldChar(char ch)
    {
        if (ch < '\u0080')
        {
            return char.ToLowerInvariant(ch);
        }

        if (ch is 'đ' or 'Đ')
        {
            return 'd';
        }

        if (char.IsSurrogate(ch))
        {
            return ch;
        }

        Span<char> decomposed = stackalloc char[8];
        return new ReadOnlySpan<char>(in ch).TryNormalize(decomposed, out int written, NormalizationForm.FormD) && written > 0
            && !IsMark(decomposed[0])
            ? char.ToLowerInvariant(decomposed[0])
            : char.ToLowerInvariant(ch);
    }
    private static bool IsMark(char ch) =>
        System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark;

    private readonly record struct Candidate(int Start, int Length, FindingEvidence Evidence);
}
