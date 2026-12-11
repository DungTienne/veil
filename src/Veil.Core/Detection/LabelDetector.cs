using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>
/// Finds the value that follows a label ("Họ tên: Nguyễn Văn An"). The label is kept; only the value is reported.
/// Labels ignore case but not diacritics, must be whole words, and may be followed by <c>:</c>, <c>-</c>, <c>–</c> or <c>=</c>.
/// </summary>
public sealed class LabelDetector : IDetector
{
    private readonly string _ruleId;
    private readonly LiteralSetRegex? _labels;
    private readonly LabelValueEnd _end;
    private readonly int _wordCount;

    /// <summary>Creates the detector. A rule without usable labels yields a detector that finds nothing.</summary>
    /// <param name="rule">The label rule.</param>
    /// <exception cref="ArgumentException">The end is <see cref="LabelValueEnd.WordCount"/> and the word count is below 1.</exception>
    public LabelDetector(LabelRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.End == LabelValueEnd.WordCount && rule.WordCount < 1)
        {
            throw new ArgumentException("The word count must be at least 1.", nameof(rule));
        }

        _ruleId = rule.Id;
        _end = rule.End;
        _wordCount = rule.WordCount;
        List<string> labels = LiteralSetRegex.Clean(rule.Labels, stripTrailingColon: true, ignoreCase: true);
        _labels = labels.Count == 0 ? null : new LiteralSetRegex(labels, ignoreCase: true, wholeWord: true);
    }

    /// <inheritdoc />
    public IEnumerable<Finding> Detect(TextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        if (_labels is null || segment.Text.Length == 0)
        {
            return [];
        }

        ComposedText composed = ComposedText.From(segment.Text);
        string text = composed.Text;
        List<(int Start, int Length)>? labelMatches = _labels.FindMatches(text);
        if (labelMatches is null)
        {
            return [];
        }

        List<Finding>? findings = null;
        int consumedEnd = 0;
        foreach ((int labelStart, int labelLength) in labelMatches)
        {
            // A label inside the value of the previous label is part of that value.
            if (labelStart < consumedEnd)
            {
                continue;
            }

            int valueStart = SkipSeparator(text, labelStart + labelLength);
            int valueEnd = _end switch
            {
                LabelValueEnd.Punctuation => FindPunctuationEnd(text, valueStart),
                LabelValueEnd.WordCount => FindWordsEnd(text, valueStart, _wordCount),
                _ => FindLineEnd(text, valueStart),
            };
            consumedEnd = Math.Max(valueEnd, valueStart);
            while (valueEnd > valueStart && char.IsWhiteSpace(text[valueEnd - 1]))
            {
                valueEnd--;
            }

            if (valueEnd > valueStart)
            {
                (findings ??= []).Add(CustomFinding.Create(segment, composed, valueStart, valueEnd - valueStart, _ruleId));
            }
        }

        return findings ?? [];
    }

    private static bool IsLineBreak(char ch) => ch is '\n' or '\r' or '\v' or '\u0085' or '\u2028' or '\u2029';

    private static bool IsInlineSpace(char ch) => char.IsWhiteSpace(ch) && !IsLineBreak(ch);

    private static int SkipInlineSpaces(string text, int index)
    {
        while (index < text.Length && IsInlineSpace(text[index]))
        {
            index++;
        }

        return index;
    }

    // After a label: optional spaces, one optional separator, optional spaces. Never crosses a line break.
    private static int SkipSeparator(string text, int index)
    {
        index = SkipInlineSpaces(text, index);
        if (index < text.Length && text[index] is ':' or '-' or '–' or '=')
        {
            index = SkipInlineSpaces(text, index + 1);
        }

        return index;
    }

    private static int FindLineEnd(string text, int index)
    {
        while (index < text.Length && !IsLineBreak(text[index]))
        {
            index++;
        }

        return index;
    }

    // A '.' only ends the value before whitespace or at the end, so "0912.345.678" and "a.b@c.vn" stay whole.
    private static int FindPunctuationEnd(string text, int index)
    {
        for (; index < text.Length; index++)
        {
            char ch = text[index];
            if (ch is ',' or ';' or '!' or '?' || IsLineBreak(ch))
            {
                break;
            }

            if (ch == '.' && (index + 1 == text.Length || char.IsWhiteSpace(text[index + 1])))
            {
                break;
            }
        }

        return index;
    }

    // Words are runs of non-whitespace separated by spaces on the same line.
    private static int FindWordsEnd(string text, int index, int wordCount)
    {
        int end = index;
        for (int word = 0; word < wordCount; word++)
        {
            if (word > 0)
            {
                index = SkipInlineSpaces(text, index);
            }

            if (index >= text.Length || char.IsWhiteSpace(text[index]))
            {
                break;
            }

            while (index < text.Length && !char.IsWhiteSpace(text[index]))
            {
                index++;
            }

            end = index;
        }

        return end;
    }
}
