using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Documents.Xlsx;

namespace Veil.Core.Documents.Docx;

/// <summary>
/// The relationship changes one part of the output needs while its stories are rewritten: new targets for edited
/// hyperlinks, removal of embedded objects, and removal of hyperlink targets that no hyperlink uses any more (a hyperlink
/// inside deleted text is gone, but its relationship would still spell the address). The changes are made together at the
/// end, <see cref="Commit"/>, because the part may still be streaming while the stories are written.
/// </summary>
internal sealed class PartRelationships
{
    private readonly OpenXmlPartContainer _container;
    private readonly HashSet<string> _used = new(StringComparer.Ordinal);
    private readonly List<string> _objects = [];
    private readonly bool _keepUnused;
    private Dictionary<string, string>? _replaced;

    /// <summary>Creates the changes of one part.</summary>
    /// <param name="container">The part of the output package.</param>
    /// <param name="keepUnused">True for a restore: the hyperlink targets that no hyperlink uses stay (only edited targets change).</param>
    public PartRelationships(OpenXmlPartContainer container, bool keepUnused = false)
    {
        _container = container;
        _keepUnused = keepUnused;
        Targets = StoryReader.LoadExternalTargets(container);
    }

    /// <summary>The scanned external hyperlink targets of the part as read, by relationship id.</summary>
    public IReadOnlyDictionary<string, string> Targets { get; }

    /// <summary>The relationship ids of the hyperlinks that remain; fed by <see cref="RevisionAcceptor"/>.</summary>
    public ISet<string> UsedHyperlinks => _used;

    /// <summary>
    /// Gives a relationship a new target. Several hyperlinks may share one relationship; they all follow, and when
    /// several edits name different targets the first one wins.
    /// </summary>
    /// <param name="id">The relationship id.</param>
    /// <param name="target">The new target text.</param>
    public void ReplaceTarget(string id, string target) => (_replaced ??= new Dictionary<string, string>(StringComparer.Ordinal)).TryAdd(id, target);

    /// <summary>Marks the relationship of an embedded object for removal.</summary>
    /// <param name="id">The relationship id.</param>
    public void RemoveObject(string id) => _objects.Add(id);

    /// <summary>Notes the hyperlinks that remain below an element (used for parts that are not streamed).</summary>
    /// <param name="root">The root of the part.</param>
    public void MarkUsedIn(OpenXmlElement root)
    {
        for (OpenXmlElement? child = root.FirstChild; child is not null; child = child.NextSibling())
        {
            if (child.LocalName == "hyperlink"
                && ParagraphText.GetAttribute(child, "id", ParagraphText.RelationshipsNamespace) is { } id)
            {
                _used.Add(id);
            }

            if (child.HasChildren)
            {
                MarkUsedIn(child);
            }
        }
    }

    /// <summary>Makes the changes in the part.</summary>
    public void Commit()
    {
        foreach (string id in Targets.Keys)
        {
            if (!_keepUnused && !_used.Contains(id))
            {
                _container.DeleteReferenceRelationship(id);
            }
            else if ((_keepUnused || _used.Contains(id)) && _replaced is not null && _replaced.TryGetValue(id, out string? target))
            {
                // A relationship cannot be edited in place; the same id keeps every hyperlink that uses it working.
                _container.DeleteReferenceRelationship(id);
                _container.AddHyperlinkRelationship(HyperlinkTargets.ToUri(target), isExternal: true, id);
            }
        }

        foreach (string id in _objects)
        {
            if (_container.TryGetPartById(id, out OpenXmlPart? part))
            {
                _container.DeletePart(part);
            }
            else if (_container.ExternalRelationships.Any(relationship => relationship.Id == id))
            {
                _container.DeleteExternalRelationship(id);
            }
        }
    }
}
