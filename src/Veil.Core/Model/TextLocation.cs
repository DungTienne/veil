namespace Veil.Core.Model;

/// <summary>Location of a segment inside a plain text source.</summary>
/// <param name="DocumentId">Identifies the document the text belongs to.</param>
/// <param name="SegmentIndex">Zero-based index of the segment within the document.</param>
public sealed record TextLocation(string DocumentId, int SegmentIndex) : Location(DocumentId);
