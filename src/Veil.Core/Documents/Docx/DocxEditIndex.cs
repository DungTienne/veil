using Veil.Core.Documents.Xlsx;
using Veil.Core.Model;

namespace Veil.Core.Documents.Docx;

/// <summary>Identifies a story or part of the document: its kind and its <see cref="DocxLocation.PartIndex"/>.</summary>
internal readonly record struct StoryKey(DocxPart Part, int PartIndex);

/// <summary>Identifies one segment inside a story: the paragraph, what of the paragraph it holds, and its index.</summary>
internal readonly record struct SegmentKey(int Paragraph, DocxContent Content, int Index);

/// <summary>The edits of one story or part, looked up by the key of the segment.</summary>
internal sealed class StoryEdits
{
    private readonly Dictionary<SegmentKey, EditGroup> _groups = [];
    private readonly HashSet<int> _paragraphs = [];

    /// <summary>All groups of the story.</summary>
    public IEnumerable<EditGroup> Groups => _groups.Values;

    /// <summary>True when some segment of the paragraph has edits.</summary>
    /// <param name="paragraph">The paragraph number.</param>
    public bool HasParagraph(int paragraph) => _paragraphs.Contains(paragraph);

    /// <summary>Finds the edits of a segment.</summary>
    public bool TryGet(int paragraph, DocxContent content, int index, out EditGroup group) =>
        _groups.TryGetValue(new SegmentKey(paragraph, content, index), out group!);

    /// <summary>Adds an edit to the group of its segment.</summary>
    public void Add(SegmentKey key, TextEdit edit)
    {
        if (!_groups.TryGetValue(key, out EditGroup? group))
        {
            group = new EditGroup();
            _groups.Add(key, group);
        }

        _paragraphs.Add(key.Paragraph);
        group.Add(edit.Start, edit.Length, edit.Replacement);
    }
}

/// <summary>
/// The approved edits of a document, grouped by story and segment. Only what identifies the segment is used: the story,
/// the paragraph, the kind of content and its index; the table cell and the text box flag of a location follow from them.
/// </summary>
internal sealed class DocxEditIndex
{
    private readonly Dictionary<StoryKey, StoryEdits> _stories = [];

    /// <summary>Groups the edits and checks what can be checked without reading the text.</summary>
    /// <param name="edits">The approved edits.</param>
    /// <param name="documentId">The id of the document the edits must belong to.</param>
    /// <exception cref="ArgumentException">An edit does not point at this document or has impossible offsets.</exception>
    public static DocxEditIndex Build(IReadOnlyList<TextEdit> edits, string documentId)
    {
        ArgumentNullException.ThrowIfNull(edits);

        var index = new DocxEditIndex();
        foreach (TextEdit edit in edits)
        {
            ArgumentNullException.ThrowIfNull(edit);
            ArgumentNullException.ThrowIfNull(edit.Replacement);

            if (edit.Location is not DocxLocation location
                || !string.Equals(location.DocumentId, documentId, StringComparison.Ordinal)
                || location.Paragraph < 0
                || location.Index < 0)
            {
                throw new ArgumentException("An edit does not point at a text segment of the document.", nameof(edits));
            }

            if (edit.Start < 0 || edit.Length < 0)
            {
                throw new ArgumentException("An edit lies outside its text segment.", nameof(edits));
            }

            var story = new StoryKey(location.Part, location.PartIndex);
            if (!index._stories.TryGetValue(story, out StoryEdits? storyEdits))
            {
                storyEdits = new StoryEdits();
                index._stories.Add(story, storyEdits);
            }

            storyEdits.Add(new SegmentKey(location.Paragraph, location.Content, location.Index), edit);
        }

        return index;
    }

    /// <summary>The edits of a story or part, or null when it has none.</summary>
    /// <param name="part">The kind of story or part.</param>
    /// <param name="partIndex">Which one of the kind.</param>
    public StoryEdits? For(DocxPart part, int partIndex) => _stories.GetValueOrDefault(new StoryKey(part, partIndex));

    /// <summary>Fails when an edit pointed at a segment that the writer never met.</summary>
    /// <exception cref="ArgumentException">Some edit points at no segment of the document.</exception>
    public void ThrowIfAnyUnconsumed()
    {
        foreach (StoryEdits story in _stories.Values)
        {
            foreach (EditGroup group in story.Groups)
            {
                if (!group.Consumed)
                {
                    throw new ArgumentException("An edit does not point at a text segment of the document.");
                }
            }
        }
    }
}
