using Veil.Core.Model;

namespace Veil.Core.Detection;

/// <summary>Builds findings for user-defined rules, which are always <see cref="FindingKind.Custom"/> with High confidence.</summary>
internal static class CustomFinding
{
    /// <summary>Creates a finding from a span of the composed text; offsets and value refer to the original text.</summary>
    /// <param name="segment">The segment the span belongs to.</param>
    /// <param name="composed">The composed text the span offsets refer to.</param>
    /// <param name="start">Start of the span in the composed text.</param>
    /// <param name="length">Length of the span in the composed text.</param>
    /// <param name="ruleId">Id of the rule that selected the span.</param>
    /// <param name="evidence">Why the rule selected the span; defaults to the rule alone (keyword, pattern and label rules).</param>
    public static Finding Create(
        TextSegment segment,
        in ComposedText composed,
        int start,
        int length,
        string ruleId,
        FindingEvidence evidence = FindingEvidence.CustomRule)
    {
        (int originalStart, int originalLength) = composed.MapSpan(start, length);
        return new Finding(
            segment.Location,
            originalStart,
            originalLength,
            FindingKind.Custom,
            segment.Text.Substring(originalStart, originalLength),
            Confidence.High,
            ruleId)
        {
            Evidence = evidence,
        };
    }

    /// <summary>
    /// True for the text of a spreadsheet cell, of a formula string literal or of a paragraph in a Word table cell, the
    /// only places column and row rules apply to.
    /// </summary>
    public static bool IsTableValue(TextSegment segment) =>
        segment.Location is XlsxLocation { Part: XlsxPart.Cell or XlsxPart.Formula }
            or DocxLocation { Content: DocxContent.Paragraph, Cell: not null };

    /// <summary>
    /// Creates a finding that covers the whole segment text without its leading and trailing whitespace. It is for the
    /// column and row rules, which select a value by the header of its column.
    /// </summary>
    /// <returns>The finding, or null when the text is blank.</returns>
    public static Finding? CreateWholeText(TextSegment segment, string ruleId)
    {
        ComposedText composed = ComposedText.From(segment.Text);
        ReadOnlySpan<char> text = composed.Text;
        ReadOnlySpan<char> trimmed = text.Trim();
        if (trimmed.IsEmpty)
        {
            return null;
        }

        int start = text.Length - text.TrimStart().Length;
        return Create(segment, composed, start, trimmed.Length, ruleId, FindingEvidence.CustomRule | FindingEvidence.ColumnHeader);
    }
}
