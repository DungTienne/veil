using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Office2013.Word;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Veil.Core.Documents;

namespace Veil.Core.Metadata;

/// <summary>
/// Removes the hidden information that only a Word document has: comments with their anchors and parts, the names in the
/// people list, the revision ids, the document variables and the attached template. The package-level items (the core and
/// extended properties, the preview picture, the printer settings) are done by <see cref="PackagePropertiesCleaner"/>.
/// </summary>
internal static class DocxMetadataCleaner
{
    private const string WordprocessingMlNamespace = WordXml.WordNamespace;
    private const string DateUtcName = "dateUtc";

    /// <summary>Cleans an open document. With the master switch off nothing is done here.</summary>
    /// <param name="document">A document opened for writing, without auto-save.</param>
    /// <param name="options">What to remove.</param>
    /// <param name="tally">Collects the counts.</param>
    /// <param name="ct">Cancels the operation.</param>
    public static void Clean(WordprocessingDocument document, MetadataOptions options, MetadataTally tally, CancellationToken ct)
    {
        if (!options.Enabled)
        {
            return;
        }

        MainDocumentPart main = document.MainDocumentPart
            ?? throw new DocumentReadException(FileErrorCode.Corrupted, "The file has no document.");

        // The numbers of the aliases follow the order of first appearance: the comments first, then the people list.
        var aliases = new AuthorAliases();
        CleanComments(main, options, aliases, tally);
        CleanSettings(main, options, tally);
        PackagePropertiesCleaner.RemovePrinterSettings(document, tally);

        foreach (OpenXmlPart part in ListStoryParts(main))
        {
            ct.ThrowIfCancellationRequested();
            var filter = new DocxStoryFilter(options.Comments);
            StreamingPartRewriter.Rewrite(part, filter, ct);
            if (filter.RemovedRsids)
            {
                tally.Add(MetadataCategory.DatesAndHistory);
            }
        }
    }

    // Every part that holds text or styles and can carry revision ids or comment anchors; each part once.
    private static List<OpenXmlPart> ListStoryParts(MainDocumentPart main)
    {
        var parts = new List<OpenXmlPart> { main };
        parts.AddRange(main.HeaderParts);
        parts.AddRange(main.FooterParts);
        AddIfPresent(parts, main.FootnotesPart);
        AddIfPresent(parts, main.EndnotesPart);
        AddIfPresent(parts, main.StyleDefinitionsPart);
        if (main.GlossaryDocumentPart is { } glossary)
        {
            parts.Add(glossary);
            AddIfPresent(parts, glossary.StyleDefinitionsPart);
        }

        return parts;
    }

    private static void AddIfPresent(List<OpenXmlPart> parts, OpenXmlPart? part)
    {
        if (part is not null)
        {
            parts.Add(part);
        }
    }

    private static void CleanComments(MainDocumentPart main, MetadataOptions options, AuthorAliases aliases, MetadataTally tally)
    {
        List<(OpenXmlPart Part, CommentPartKind Kind)> parts = [.. main.Parts
            .Select(pair => (pair.OpenXmlPart, Kind: Classify(pair.OpenXmlPart.RelationshipType)))
            .Where(item => item.Kind != CommentPartKind.None)];

        if (options.Comments)
        {
            foreach ((OpenXmlPart part, CommentPartKind kind) in parts)
            {
                // Each comment counts 1; each of the other parts that belong to comments counts 1.
                tally.Add(MetadataCategory.Comments, kind == CommentPartKind.Comments ? CountComments(part) : 1);
                main.DeletePart(part);
            }

            return;
        }

        foreach ((OpenXmlPart part, _) in parts.Where(item => item.Kind == CommentPartKind.Comments))
        {
            EditComments(part, options, aliases, tally);
        }

        foreach ((OpenXmlPart part, CommentPartKind kind) in parts.Where(item => item.Kind is CommentPartKind.People or CommentPartKind.Extensible))
        {
            if (kind == CommentPartKind.People)
            {
                EditPeople(part, options, aliases, tally);
            }
            else
            {
                EditExtensible(part, tally);
            }
        }
    }

    private static int CountComments(OpenXmlPart part) => part.RootElement?.Elements<Comment>().Count() ?? 0;

    // The comments that stay: the names become aliases, the dates go (the date of a comment is a time stamp of the editing).
    private static void EditComments(OpenXmlPart part, MetadataOptions options, AuthorAliases aliases, MetadataTally tally)
    {
        if (part.RootElement is not { } root)
        {
            return;
        }

        foreach (Comment comment in root.Elements<Comment>())
        {
            if (options.Authors)
            {
                string? author = comment.Author?.Value;
                string? initials = comment.Initials?.Value;
                string? name = !string.IsNullOrWhiteSpace(author) ? author : initials;
                if (!string.IsNullOrWhiteSpace(name))
                {
                    if (author is not null)
                    {
                        comment.Author = aliases.NameFor(name);
                    }

                    if (initials is not null)
                    {
                        comment.Initials = aliases.InitialsFor(name);
                    }

                    tally.Add(MetadataCategory.Authors);
                }
            }

            if (comment.Date is not null)
            {
                comment.Date = null;
                tally.Add(MetadataCategory.DatesAndHistory);
            }
        }

        if (WordXml.RemoveRsids(root))
        {
            tally.Add(MetadataCategory.DatesAndHistory);
        }

        root.Save();
    }

    // The people list: the name becomes the alias of the same person in the comments, and the identity of the account goes.
    private static void EditPeople(OpenXmlPart part, MetadataOptions options, AuthorAliases aliases, MetadataTally tally)
    {
        if (!options.Authors || part.RootElement is not { } root)
        {
            return;
        }

        foreach (Person person in root.Elements<Person>())
        {
            if (!string.IsNullOrWhiteSpace(person.Author?.Value))
            {
                person.Author = aliases.NameFor(person.Author.Value);
                tally.Add(MetadataCategory.Authors);
            }

            person.RemoveAllChildren<PresenceInfo>();
        }

        root.Save();
    }

    // The time stamps of the comments in the extensible part (comments that stay).
    private static void EditExtensible(OpenXmlPart part, MetadataTally tally)
    {
        if (part.RootElement is not { } root)
        {
            return;
        }

        int removed = 0;
        foreach (OpenXmlElement element in root.Descendants().ToList())
        {
            foreach (OpenXmlAttribute attribute in element.GetAttributes())
            {
                if (attribute.LocalName == DateUtcName)
                {
                    element.RemoveAttribute(attribute.LocalName, attribute.NamespaceUri);
                    removed++;
                }
            }
        }

        if (removed > 0)
        {
            tally.Add(MetadataCategory.DatesAndHistory, removed);
            root.Save();
        }
    }

    private static void CleanSettings(MainDocumentPart main, MetadataOptions options, MetadataTally tally)
    {
        if (main.DocumentSettingsPart is not { } settingsPart || settingsPart.RootElement is not { } settings)
        {
            return;
        }

        bool changed = false;
        if (settings.GetFirstChild<AttachedTemplate>() is { } template)
        {
            // The template is an external link to a file on the machine of the author.
            string? relationshipId = template.Id?.Value;
            template.Remove();
            if (relationshipId is not null && settingsPart.ExternalRelationships.Any(relationship => relationship.Id == relationshipId))
            {
                settingsPart.DeleteExternalRelationship(relationshipId);
            }

            tally.Add(MetadataCategory.Paths);
            changed = true;
        }

        if (options.CustomProperties && settings.GetFirstChild<DocumentVariables>() is { } variables)
        {
            tally.Add(MetadataCategory.CustomProperties, variables.Elements<DocumentVariable>().Count());
            variables.Remove();
            changed = true;
        }

        if (WordXml.RemoveRsids(settings))
        {
            tally.Add(MetadataCategory.DatesAndHistory);
            changed = true;
        }

        if (changed)
        {
            settings.Save();
        }
    }

    private static CommentPartKind Classify(string relationshipType)
    {
        // The part types are told apart by the end of the relationship type, which is the same in every Office version.
        if (relationshipType.EndsWith("/comments", StringComparison.Ordinal))
        {
            return CommentPartKind.Comments;
        }

        if (relationshipType.EndsWith("/people", StringComparison.Ordinal))
        {
            return CommentPartKind.People;
        }

        if (relationshipType.EndsWith("/commentsExtensible", StringComparison.Ordinal))
        {
            return CommentPartKind.Extensible;
        }

        return relationshipType.EndsWith("/commentsExtended", StringComparison.Ordinal) || relationshipType.EndsWith("/commentsIds", StringComparison.Ordinal)
            ? CommentPartKind.Other
            : CommentPartKind.None;
    }

    private enum CommentPartKind
    {
        None,
        Comments,
        People,
        Extensible,
        Other,
    }
}
