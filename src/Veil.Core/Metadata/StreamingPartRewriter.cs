using System.Collections.ObjectModel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

namespace Veil.Core.Metadata;

/// <summary>
/// Rewrites a part of an open package element by element, with <see cref="OpenXmlReader"/> and <see cref="OpenXmlWriter"/>,
/// so a part of any size (the body of a long document, a worksheet) never exists as a tree in memory: only the small units
/// a filter asks for are loaded, one at a time.
/// </summary>
/// <remarks>
/// A part cannot be read and written at once, so the new content goes to a buffer first: memory for a small part, a
/// temporary file (deleted when closed) for a big one, and is copied into the part at the end. A part that the filter did
/// not change is left alone.
/// </remarks>
internal static class StreamingPartRewriter
{
    private const long MemoryLimit = 4 * 1024 * 1024;
    private const int CheckInterval = 512;

    /// <summary>Rewrites a part.</summary>
    /// <param name="part">The part, in a package opened for writing. Its root element must not have been loaded.</param>
    /// <param name="filter">The rules.</param>
    /// <param name="ct">Cancels the operation.</param>
    /// <returns>True when the part was changed.</returns>
    public static bool Rewrite(OpenXmlPart part, StreamFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(filter);

        using Stream buffer = CreateBuffer(part);
        using (OpenXmlReader reader = OpenXmlReader.Create(part))
        {
            using var writer = OpenXmlWriter.Create(buffer);
            Copy(reader, writer, filter, ct);
        }

        if (!filter.Changed)
        {
            return false;
        }

        buffer.Position = 0;
        part.FeedData(buffer);
        return true;
    }

    private static void Copy(OpenXmlReader reader, OpenXmlWriter writer, StreamFilter filter, CancellationToken ct)
    {
        writer.WriteStartDocument(true);
        int sinceCheck = 0;
        while (reader.Read())
        {
            if (++sinceCheck == CheckInterval)
            {
                sinceCheck = 0;
                ct.ThrowIfCancellationRequested();
            }

            if (reader.IsEndElement)
            {
                writer.WriteEndElement();
                continue;
            }

            if (!reader.IsStartElement)
            {
                continue;
            }

            if (reader.Depth > 0 && filter.DropsElement(reader.LocalName, reader.NamespaceUri, reader.Attributes))
            {
                // Loading the element skips it together with its content; a dropped element is small.
                _ = reader.LoadCurrentElement();
                filter.MarkChanged();
                continue;
            }

            if (reader.Depth > 0 && filter.IsUnit(reader.ElementType))
            {
                OpenXmlElement unit = reader.LoadCurrentElement()!;
                if (filter.CleanUnit(unit))
                {
                    writer.WriteElement(unit);
                }

                continue;
            }

            WriteStart(reader, writer, filter);
            string text = reader.GetText();
            if (text.Length > 0)
            {
                writer.WriteString(text);
            }
        }
    }

    private static void WriteStart(OpenXmlReader reader, OpenXmlWriter writer, StreamFilter filter)
    {
        ReadOnlyCollection<OpenXmlAttribute> attributes = reader.Attributes;
        List<OpenXmlAttribute>? mapped = null;
        string elementName = reader.LocalName;
        for (int i = 0; i < attributes.Count; i++)
        {
            AttributeAction action = filter.MapAttribute(elementName, attributes[i], out OpenXmlAttribute replacement);
            if (action == AttributeAction.Keep)
            {
                mapped?.Add(attributes[i]);
                continue;
            }

            if (mapped is null)
            {
                mapped = new List<OpenXmlAttribute>(attributes.Count);
                for (int before = 0; before < i; before++)
                {
                    mapped.Add(attributes[before]);
                }
            }

            if (action == AttributeAction.Replace)
            {
                mapped.Add(replacement);
            }

            filter.MarkChanged();
        }

        if (mapped is null)
        {
            writer.WriteStartElement(reader);
        }
        else
        {
            writer.WriteStartElement(reader, mapped, reader.NamespaceDeclarations);
        }
    }

    private static Stream CreateBuffer(OpenXmlPart part)
    {
        long length;
        using (Stream source = part.GetStream(FileMode.Open, FileAccess.Read))
        {
            length = source.CanSeek ? source.Length : long.MaxValue;
        }

        if (length <= MemoryLimit)
        {
            return new MemoryStream();
        }

        // The content is already redacted by the time the cleaner runs, and the file goes away with the stream.
        return new FileStream(
            Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()),
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.None,
            bufferSize: 81920,
            FileOptions.DeleteOnClose | FileOptions.SequentialScan);
    }
}
