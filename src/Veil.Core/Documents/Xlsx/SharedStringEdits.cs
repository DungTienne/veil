using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Collects what the cells do to the shared string table while the sheets are rewritten, then rewrites the table:
/// items made for edited cells are appended, and items that no cell points at any more are emptied (indexes stay stable).
/// </summary>
internal sealed class SharedStringEdits
{
    private readonly int _originalCount;
    private readonly bool[] _referenced;
    private readonly bool[] _replaced;
    private readonly Dictionary<string, int> _requestIndexes = new(StringComparer.Ordinal);
    private readonly List<(int OldIndex, ResolvedEdit[] Edits)> _requests = [];
    private bool _anyReplaced;

    /// <summary>Creates the tracker for a table of the given size.</summary>
    /// <param name="originalCount">Number of items of the source table.</param>
    public SharedStringEdits(int originalCount)
    {
        _originalCount = originalCount;
        _referenced = new bool[originalCount];
        _replaced = new bool[originalCount];
    }

    /// <summary>True when the table must be rewritten.</summary>
    public bool NeedsRewrite => _requests.Count > 0 || _anyReplaced;

    /// <summary>
    /// Records that a cell stopped pointing at an item without getting a new one (a restored cell that became a number), so
    /// the item is emptied when no other cell uses it.
    /// </summary>
    /// <param name="index">Index of the item the cell used to point at.</param>
    public void MarkReplaced(int index)
    {
        if ((uint)index < (uint)_replaced.Length)
        {
            _replaced[index] = true;
            _anyReplaced = true;
        }
    }

    /// <summary>Records that a cell of the output still points at an item.</summary>
    /// <param name="index">Index of the item.</param>
    public void MarkReferenced(int index)
    {
        if ((uint)index < (uint)_referenced.Length)
        {
            _referenced[index] = true;
        }
    }

    /// <summary>Asks for a new item that is the old one with the edits applied, and returns its index.</summary>
    /// <param name="oldIndex">Index of the item the cell used to point at.</param>
    /// <param name="edits">The edits, offsets counted over the visible text of the item.</param>
    public int Request(int oldIndex, ResolvedEdit[] edits)
    {
        _replaced[oldIndex] = true;

        // Cells that get the same edit of the same item share one new item.
        string key = BuildKey(oldIndex, edits);
        if (!_requestIndexes.TryGetValue(key, out int index))
        {
            index = _originalCount + _requests.Count;
            _requests.Add((oldIndex, edits));
            _requestIndexes.Add(key, index);
        }

        return index;
    }

    /// <summary>Streams the source table into the output part with the changes applied.</summary>
    /// <param name="source">The shared string table part of the source package.</param>
    /// <param name="output">The same part of the output package; its content is replaced.</param>
    /// <param name="ct">Cancels the operation.</param>
    public void Rewrite(SharedStringTablePart source, SharedStringTablePart output, CancellationToken ct)
    {
        var wanted = new HashSet<int>();
        foreach ((int oldIndex, _) in _requests)
        {
            wanted.Add(oldIndex);
        }

        var templates = new Dictionary<int, SharedStringItem>();

        using OpenXmlReader reader = OpenXmlReader.Create(source);
        using OpenXmlWriter writer = OpenXmlWriter.Create(output);
        writer.WriteStartDocument(true);

        int itemIndex = 0;
        bool appended = false;
        int depth = -1;
        while (reader.Read())
        {
            if (reader.IsEndElement)
            {
                depth--;
                if (depth < 0)
                {
                    // The root closes: new items go last unless an extension list already pushed them out.
                    if (!appended)
                    {
                        AppendNewItems(writer, templates);
                    }
                }

                writer.WriteEndElement();
                continue;
            }

            if (!reader.IsStartElement)
            {
                continue;
            }

            if (reader.Depth == 0)
            {
                depth = 0;
                writer.WriteStartElement(reader, WithUniqueCount(reader), reader.NamespaceDeclarations);
            }
            else if (reader.ElementType == typeof(SharedStringItem))
            {
                ct.ThrowIfCancellationRequested();
                var item = (SharedStringItem)reader.LoadCurrentElement()!;
                if (wanted.Contains(itemIndex))
                {
                    templates[itemIndex] = (SharedStringItem)item.CloneNode(true);
                }

                // An item that was replaced and is referenced by no cell any more must not keep its old text.
                writer.WriteElement(_replaced[itemIndex] && !_referenced[itemIndex] ? new SharedStringItem(new Text(string.Empty)) : item);
                itemIndex++;
            }
            else
            {
                // Extension list or anything else at the first level: copied whole, after the new items (schema order).
                if (!appended)
                {
                    AppendNewItems(writer, templates);
                    appended = true;
                }

                writer.WriteElement(reader.LoadCurrentElement()!);
            }
        }
    }

    private static string BuildKey(int oldIndex, ResolvedEdit[] edits)
    {
        var builder = new StringBuilder();
        builder.Append(oldIndex.ToString(CultureInfo.InvariantCulture));
        foreach (ResolvedEdit edit in edits)
        {
            builder.Append(CultureInfo.InvariantCulture, $"|{edit.Start},{edit.End},{edit.Replacement.Length}:{edit.Replacement}");
        }

        return builder.ToString();
    }

    private List<OpenXmlAttribute> WithUniqueCount(OpenXmlReader reader)
    {
        // The table grows; count (references) is only a hint and stays as it was.
        var attributes = new List<OpenXmlAttribute>();
        foreach (OpenXmlAttribute attribute in reader.Attributes)
        {
            if (attribute.LocalName == "uniqueCount")
            {
                string total = (_originalCount + _requests.Count).ToString(CultureInfo.InvariantCulture);
                attributes.Add(new OpenXmlAttribute(attribute.Prefix, attribute.LocalName, attribute.NamespaceUri, total));
            }
            else
            {
                attributes.Add(attribute);
            }
        }

        return attributes;
    }

    private void AppendNewItems(OpenXmlWriter writer, Dictionary<int, SharedStringItem> templates)
    {
        foreach ((int oldIndex, ResolvedEdit[] edits) in _requests)
        {
            var item = (SharedStringItem)templates[oldIndex].CloneNode(true);
            StringItemEditor.Apply(item, edits);
            writer.WriteElement(item);
        }
    }
}
