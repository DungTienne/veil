using System.Xml;
using System.Xml.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Veil.Core.Metadata;

/// <summary>
/// Comments of a workbook: the notes (legacy comments, with the shapes they have in the VML drawing of the sheet), the
/// threaded comments and the list of the people who wrote them. They are removed, or, when they stay, the names in them
/// become aliases and the time stamps go.
/// </summary>
internal static class XlsxCommentsCleaner
{
    private const string VmlNamespace = "urn:schemas-microsoft-com:vml";
    private const string ExcelNamespace = "urn:schemas-microsoft-com:office:excel";

    // Excel gives a threaded comment a note of its own for older readers, written by "tc={id of the comment}". That is a link,
    // not a name: renaming it would cut the thread from its note.
    private const string ThreadedCommentAuthorPrefix = "tc=";

    /// <summary>Handles the comments of one worksheet.</summary>
    /// <param name="sheet">The worksheet part.</param>
    /// <param name="options">What to remove.</param>
    /// <param name="aliases">The aliases of the file.</param>
    /// <param name="tally">Collects the counts.</param>
    /// <returns>The relationship ids of the legacy drawing parts that were removed, so the sheet can drop its <c>legacyDrawing</c>.</returns>
    public static HashSet<string> CleanSheet(WorksheetPart sheet, MetadataOptions options, AuthorAliases aliases, MetadataTally tally)
    {
        var removedDrawings = new HashSet<string>(StringComparer.Ordinal);
        foreach ((string id, OpenXmlPart part) in ListParts(sheet))
        {
            string type = part.RelationshipType;
            if (type.EndsWith("/comments", StringComparison.Ordinal))
            {
                if (options.Comments)
                {
                    tally.Add(MetadataCategory.Comments, part.RootElement?.Descendants<Comment>().Count() ?? 0);
                    sheet.DeletePart(id);
                }
                else if (options.Authors)
                {
                    AliasNotes(part, aliases, tally);
                }
            }
            else if (type.EndsWith("/threadedComment", StringComparison.Ordinal))
            {
                if (options.Comments)
                {
                    tally.Add(MetadataCategory.Comments, CountByName(part, "threadedComment"));
                    sheet.DeletePart(id);
                }
                else
                {
                    RemoveTimeStamps(part, tally);
                }
            }
            else if (type.EndsWith("/vmlDrawing", StringComparison.Ordinal) && options.Comments && RemoveNoteShapes(part))
            {
                sheet.DeletePart(id);
                removedDrawings.Add(id);
            }
        }

        return removedDrawings;
    }

    /// <summary>Handles the list of people of the workbook; it goes after the sheets so the aliases of the notes are numbered first.</summary>
    /// <param name="workbook">The workbook part.</param>
    /// <param name="options">What to remove.</param>
    /// <param name="aliases">The aliases of the file.</param>
    /// <param name="tally">Collects the counts.</param>
    public static void CleanPeople(WorkbookPart workbook, MetadataOptions options, AuthorAliases aliases, MetadataTally tally)
    {
        foreach ((string id, OpenXmlPart part) in ListParts(workbook))
        {
            if (!part.RelationshipType.EndsWith("/person", StringComparison.Ordinal))
            {
                continue;
            }

            if (options.Comments)
            {
                workbook.DeletePart(id);
                tally.Add(MetadataCategory.Comments);
            }
            else if (options.Authors)
            {
                AliasPeople(part, aliases, tally);
            }
        }
    }

    private static List<(string Id, OpenXmlPart Part)> ListParts(OpenXmlPartContainer container) =>
        [.. container.Parts.Select(pair => (pair.RelationshipId, pair.OpenXmlPart))];

    private static int CountByName(OpenXmlPart part, string localName) =>
        part.RootElement?.Descendants().Count(element => element.LocalName == localName) ?? 0;

    // The authors of the notes get aliases, and so does the name that Excel writes in front of the text of a note ("Name:").
    private static void AliasNotes(OpenXmlPart part, AuthorAliases aliases, MetadataTally tally)
    {
        if (part.RootElement is not Comments root)
        {
            return;
        }

        List<Author> authors = [.. root.Authors?.Elements<Author>() ?? []];
        List<string> names = [.. authors.Select(author => author.Text ?? string.Empty)];
        for (int i = 0; i < authors.Count; i++)
        {
            if (IsPerson(names[i]))
            {
                authors[i].Text = aliases.NameFor(names[i]);
                tally.Add(MetadataCategory.Authors);
            }
        }

        foreach (Comment comment in root.CommentList?.Elements<Comment>() ?? [])
        {
            uint? index = comment.AuthorId?.Value;
            if (index is null || index >= names.Count || !IsPerson(names[(int)index]))
            {
                continue;
            }

            // The note starts with the first run "Name:" (bold, the text of the note follows in the next run), or the same
            // as plain text when the note has no runs.
            Text? first = comment.CommentText?.Elements<Run>().FirstOrDefault()?.Text ?? comment.CommentText?.Text;
            string prefix = names[(int)index] + ":";
            if (first?.Text is { } value && value.StartsWith(prefix, StringComparison.Ordinal))
            {
                first.Text = aliases.NameFor(names[(int)index]) + ":" + value[prefix.Length..];
            }
        }

        root.Save();
    }

    private static bool IsPerson(string author) =>
        !string.IsNullOrWhiteSpace(author) && !author.StartsWith(ThreadedCommentAuthorPrefix, StringComparison.Ordinal);

    // The name of a person who wrote threaded comments becomes the alias, the account (an e-mail address) goes.
    private static void AliasPeople(OpenXmlPart part, AuthorAliases aliases, MetadataTally tally)
    {
        if (part.RootElement is not { } root)
        {
            return;
        }

        foreach (OpenXmlElement person in root.Descendants().Where(element => element.LocalName == "person").ToList())
        {
            if (ElementAttributes.Get(person, "displayName") is { } name && !string.IsNullOrWhiteSpace(name))
            {
                ElementAttributes.Set(person, "displayName", aliases.NameFor(name));
                tally.Add(MetadataCategory.Authors);
            }

            ElementAttributes.Remove(person, "userId");
            ElementAttributes.Remove(person, "providerId");
        }

        root.Save();
    }

    private static void RemoveTimeStamps(OpenXmlPart part, MetadataTally tally)
    {
        if (part.RootElement is not { } root)
        {
            return;
        }

        int removed = 0;
        foreach (OpenXmlElement comment in root.Descendants().Where(element => element.LocalName == "threadedComment").ToList())
        {
            if (ElementAttributes.Remove(comment, "dT"))
            {
                removed++;
            }
        }

        if (removed > 0)
        {
            tally.Add(MetadataCategory.DatesAndHistory, removed);
            root.Save();
        }
    }

    /// <summary>
    /// Removes the shapes of notes from a VML drawing. The drawing may also hold form controls, which stay.
    /// </summary>
    /// <param name="part">A VML drawing part of a sheet.</param>
    /// <returns>True when no shape is left, so the part is to be removed; false when it was not changed or has other shapes.</returns>
    private static bool RemoveNoteShapes(OpenXmlPart part)
    {
        XDocument document;
        try
        {
            using Stream stream = part.GetStream(FileMode.Open, FileAccess.Read);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            document = XDocument.Load(reader);
        }
        catch (XmlException)
        {
            // VML that is not well-formed XML cannot be edited safely; it holds no text of a note, so it is left alone.
            return false;
        }

        if (document.Root is not { } root)
        {
            return false;
        }

        List<XElement> notes = [.. root.Elements().Where(IsNoteShape)];
        if (notes.Count == 0)
        {
            return false;
        }

        foreach (XElement note in notes)
        {
            note.Remove();
        }

        // The shape types and the layout are definitions, not shapes.
        if (!root.Elements().Any(element => element.Name.Namespace == VmlNamespace && element.Name.LocalName != "shapetype"))
        {
            return true;
        }

        using var buffer = new MemoryStream();
        document.Save(buffer);
        buffer.Position = 0;
        part.FeedData(buffer);
        return false;
    }

    private static bool IsNoteShape(XElement element) =>
        element.Name.Namespace == VmlNamespace
        && element.Descendants().Any(data =>
            data.Name.LocalName == "ClientData" && data.Name.Namespace == ExcelNamespace && (string?)data.Attribute("ObjectType") == "Note");
}
