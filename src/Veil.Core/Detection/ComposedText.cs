using System.Globalization;
using System.Text;

namespace Veil.Core.Detection;

/// <summary>
/// An NFC-composed view of a segment text, with a map back to the original offsets. Documents can store accented
/// letters as a base letter plus loose diacritics ("Unicode tổ hợp"); rules are written in composed form, so they are
/// matched against this view and the results are mapped back to the text as it is stored in the file.
/// </summary>
internal readonly struct ComposedText
{
    // Per composed char: start and end offsets (in the original text) of the text element it came from.
    // Both are null for the common case where the text is already composed (identity map).
    private readonly int[]? _startMap;
    private readonly int[]? _endMap;

    private ComposedText(string original, string text, int[]? startMap, int[]? endMap)
    {
        Original = original;
        Text = text;
        _startMap = startMap;
        _endMap = endMap;
    }

    /// <summary>The text as stored in the document.</summary>
    public string Original { get; }

    /// <summary>The composed text that rules are matched against. Lone surrogates are replaced by U+FFFD.</summary>
    public string Text { get; }

    /// <summary>True when <see cref="Text"/> maps one-to-one onto <see cref="Original"/>.</summary>
    public bool IsIdentity => _startMap is null;

    /// <summary>Creates the composed view of a text. Never throws on malformed text.</summary>
    /// <param name="text">The original text.</param>
    /// <returns>The composed view.</returns>
    public static ComposedText From(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0 || Ascii.IsValid(text))
        {
            return new ComposedText(text, text, null, null);
        }

        // Normalization rejects lone surrogates. Replacing them keeps the length, so offsets stay valid.
        string working = text.AsSpan().ContainsAnyInRange('\uD800', '\uDFFF') ? TextNormalizer.ReplaceLoneSurrogates(text) : text;
        return IsComposed(working) ? new ComposedText(text, working, null, null) : Compose(text, working);
    }

    /// <summary>Composes a rule literal (keyword, label or mask) so that it compares equal to composed document text.</summary>
    /// <param name="value">The literal.</param>
    /// <returns>The NFC form; the input when it cannot be normalized.</returns>
    public static string ComposeLiteral(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length == 0 || Ascii.IsValid(value))
        {
            return value;
        }

        string working = value.AsSpan().ContainsAnyInRange('\uD800', '\uDFFF') ? TextNormalizer.ReplaceLoneSurrogates(value) : value;
        return ComposeElement(working);
    }

    /// <summary>Maps a span of <see cref="Text"/> to the matching span of <see cref="Original"/>.</summary>
    /// <param name="start">Start offset in <see cref="Text"/>.</param>
    /// <param name="length">Length in <see cref="Text"/>.</param>
    /// <returns>The start and length in <see cref="Original"/>. A span that touches part of a text element covers all of it.</returns>
    public (int Start, int Length) MapSpan(int start, int length)
    {
        if (_startMap is null || _endMap is null)
        {
            return (start, length);
        }

        if (start >= _startMap.Length)
        {
            return (Original.Length, 0);
        }

        int originalStart = _startMap[start];
        if (length <= 0)
        {
            return (originalStart, 0);
        }

        int lastIndex = Math.Min(start + length, _endMap.Length) - 1;
        return (originalStart, _endMap[lastIndex] - originalStart);
    }

    private static bool IsComposed(string text)
    {
        try
        {
            return text.IsNormalized(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            // Not normalizable (for example a non-character). Match the text as it is.
            return true;
        }
    }

    private static string ComposeElement(string element)
    {
        try
        {
            return element.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return element;
        }
    }

    private static ComposedText Compose(string original, string working)
    {
        // Compose one text element at a time so that every composed char knows which original chars it replaces.
        var builder = new StringBuilder(working.Length);
        var startMap = new List<int>(working.Length);
        var endMap = new List<int>(working.Length);
        int index = 0;
        while (index < working.Length)
        {
            int length = StringInfo.GetNextTextElementLength(working.AsSpan(index));
            string composed = length == 1 ? working[index].ToString() : ComposeElement(working.Substring(index, length));
            builder.Append(composed);
            for (int i = 0; i < composed.Length; i++)
            {
                startMap.Add(index);
                endMap.Add(index + length);
            }

            index += length;
        }

        return new ComposedText(original, builder.ToString(), [.. startMap], [.. endMap]);
    }
}
