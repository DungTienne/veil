using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Wp = DocumentFormat.OpenXml.Drawing.Wordprocessing;

namespace Veil.Core.Documents.Docx;

/// <summary>
/// A stretch of a paragraph text that comes from one XML node: a <c>w:t</c> (or <c>w:instrText</c>) node, or a single
/// special element that stands for one character (<c>w:tab</c> for a tab, <c>w:br</c> for a line feed, ...). The writer
/// uses the pieces to turn an offset of the paragraph text back into a run and a position in its text node.
/// </summary>
/// <param name="Element">The <c>w:t</c> or <c>w:instrText</c> element, the special element, or the <c>w:fldSimple</c> element for its instruction.</param>
/// <param name="Start">Offset of the first character of the piece in the text it belongs to.</param>
/// <param name="Length">Number of characters (1 for a special element).</param>
internal readonly record struct TextPiece(OpenXmlElement Element, int Start, int Length);

/// <summary>A field that starts in a paragraph, with the text of its instruction.</summary>
internal sealed class ParagraphField
{
    private StringBuilder? _code;
    private List<TextPiece>? _pieces;

    /// <summary>Creates a field.</summary>
    /// <param name="ordinal">Position of the field among the fields that start in the paragraph.</param>
    /// <param name="simple">The <c>w:fldSimple</c> element for a simple field, or null for a complex field.</param>
    public ParagraphField(int ordinal, OpenXmlElement? simple)
    {
        Ordinal = ordinal;
        Simple = simple;
    }

    /// <summary>Position of the field among the fields that start in the paragraph.</summary>
    public int Ordinal { get; }

    /// <summary>The <c>w:fldSimple</c> element for a simple field, or null for a complex field.</summary>
    public OpenXmlElement? Simple { get; }

    /// <summary>True once the result part of the field has started (after <c>separate</c>).</summary>
    public bool InResult { get; set; }

    /// <summary>The instruction text, the instruction nodes joined.</summary>
    public string Code => _code?.ToString() ?? string.Empty;

    /// <summary>The nodes that hold the instruction; empty unless pieces were requested.</summary>
    public IReadOnlyList<TextPiece> Pieces => _pieces ?? (IReadOnlyList<TextPiece>)[];

    /// <summary>Adds the text of an instruction node.</summary>
    /// <param name="text">The node text.</param>
    /// <param name="element">The node.</param>
    /// <param name="collectPieces">True to also record the piece.</param>
    public void Append(string text, OpenXmlElement element, bool collectPieces)
    {
        if (text.Length == 0)
        {
            return;
        }

        _code ??= new StringBuilder();
        if (collectPieces)
        {
            (_pieces ??= []).Add(new TextPiece(element, _code.Length, text.Length));
        }

        _code.Append(text);
    }
}

/// <summary>A <c>w:hyperlink</c> of a paragraph.</summary>
/// <param name="Ordinal">Position among all hyperlinks of the paragraph.</param>
/// <param name="Element">The <c>w:hyperlink</c> element.</param>
/// <param name="RelationshipId">The relationship id of the external target, or null for an internal link.</param>
/// <param name="Tooltip">The tooltip, or null.</param>
internal sealed record ParagraphHyperlink(int Ordinal, OpenXmlElement Element, string? RelationshipId, string? Tooltip);

/// <summary>A drawing object of a paragraph (<c>wp:docPr</c>).</summary>
/// <param name="Element">The <c>wp:docPr</c> element.</param>
/// <param name="Description">The <c>descr</c> attribute, or null.</param>
/// <param name="Title">The <c>title</c> attribute, or null.</param>
internal sealed record ParagraphDrawing(OpenXmlElement Element, string? Description, string? Title);

/// <summary>
/// What a Word paragraph (<c>w:p</c>) holds as text, with everything a writer needs to find it again.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Text"/> is the visible text: the <c>w:t</c> nodes in order, including the runs inside <c>w:ins</c>,
/// <c>w:moveTo</c>, <c>w:hyperlink</c>, <c>w:sdt</c>, <c>w:smartTag</c>, <c>w:customXml</c>, <c>w:fldSimple</c>, and the
/// result of complex fields (between <c>separate</c> and <c>end</c>). Text of tracked deletions (<c>w:del</c>,
/// <c>w:moveFrom</c>) and field instructions (<c>w:instrText</c>) are not part of it. A tab (<c>w:tab</c>, <c>w:ptab</c>)
/// is <c>\t</c>, a break (<c>w:br</c>, <c>w:cr</c>) is <c>\n</c>, a non-breaking hyphen is <c>-</c>; soft hyphens and symbols
/// add nothing. Hidden text is included. Only the <c>mc:Choice</c> branch of markup compatibility blocks is read.
/// </para>
/// <para>
/// Text boxes (<c>w:txbxContent</c>) and nested tables are not part of the text: the text boxes are listed in
/// <see cref="TextBoxes"/> and are read as paragraphs of their own. Drawing objects (<c>wp:docPr</c>) are listed in
/// <see cref="Drawings"/>; only <c>wp:docPr</c> is read, not the <c>cNvPr</c> of a picture or shape inside the drawing.
/// Drawings, fields and hyperlinks inside tracked deletions are ignored.
/// </para>
/// <para>
/// When pieces are requested, <see cref="Pieces"/> lists the nodes that produced <see cref="Text"/> in order; the
/// offsets of the pieces are offsets into <see cref="Text"/>, so the node and the position inside it for any offset can
/// be found. The parent of a piece element is its <c>w:r</c>.
/// </para>
/// </remarks>
internal sealed class ParagraphText
{
    internal const string WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    internal const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string DrawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
    private const string CompatibilityNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    [ThreadStatic]
    private static StringBuilder? _sharedBuilder;

    private readonly bool _collectPieces;
    private StringBuilder _builder = null!;
    private StringBuilder? _deleted;
    private List<TextPiece>? _pieces;
    private List<TextPiece>? _deletedPieces;
    private List<ParagraphField>? _fields;
    private List<ParagraphField>? _openFields;
    private List<ParagraphHyperlink>? _hyperlinks;
    private List<ParagraphDrawing>? _drawings;
    private List<OpenXmlElement>? _textBoxes;
    private int _instructionDepth;

    private ParagraphText(bool collectPieces)
    {
        _collectPieces = collectPieces;
    }

    /// <summary>The visible text of the paragraph.</summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>The text of the tracked deletions of the paragraph, or an empty string.</summary>
    public string DeletedText { get; private set; } = string.Empty;

    /// <summary>The nodes of <see cref="Text"/> in order; empty unless pieces were requested.</summary>
    public IReadOnlyList<TextPiece> Pieces => _pieces ?? (IReadOnlyList<TextPiece>)[];

    /// <summary>
    /// The nodes of <see cref="DeletedText"/> in order (<c>w:delText</c>, <c>w:delInstrText</c>, and a <c>w:t</c> inside a deletion);
    /// empty unless pieces were requested. Only a restore edits them, to keep tracked changes in place.
    /// </summary>
    public IReadOnlyList<TextPiece> DeletedPieces => _deletedPieces ?? (IReadOnlyList<TextPiece>)[];

    /// <summary>The fields that start in the paragraph, in order of their start.</summary>
    public IReadOnlyList<ParagraphField> Fields => _fields ?? (IReadOnlyList<ParagraphField>)[];

    /// <summary>The hyperlinks of the paragraph in order.</summary>
    public IReadOnlyList<ParagraphHyperlink> Hyperlinks => _hyperlinks ?? (IReadOnlyList<ParagraphHyperlink>)[];

    /// <summary>The drawing objects of the paragraph in order, those inside text boxes excluded.</summary>
    public IReadOnlyList<ParagraphDrawing> Drawings => _drawings ?? (IReadOnlyList<ParagraphDrawing>)[];

    /// <summary>The <c>w:txbxContent</c> elements of the paragraph in order (the <c>mc:Fallback</c> branch excluded).</summary>
    public IReadOnlyList<OpenXmlElement> TextBoxes => _textBoxes ?? (IReadOnlyList<OpenXmlElement>)[];

    /// <summary>Reads a paragraph.</summary>
    /// <param name="paragraph">The <c>w:p</c> element (typed, or unknown inside a compatibility block).</param>
    /// <param name="collectPieces">True to also build <see cref="Pieces"/> (for a writer).</param>
    public static ParagraphText Read(OpenXmlElement paragraph, bool collectPieces = false)
    {
        ArgumentNullException.ThrowIfNull(paragraph);

        var result = new ParagraphText(collectPieces);

        // One builder per thread: paragraphs are read one after another and the text is copied out at once.
        StringBuilder builder = _sharedBuilder ??= new StringBuilder(256);
        builder.Clear();
        result._builder = builder;
        result.WalkInline(paragraph, deleted: false);
        result.Text = builder.ToString();
        builder.Clear();
        result.DeletedText = result._deleted?.ToString() ?? string.Empty;
        return result;
    }

    // The walk goes by element name, not by SDK class: elements that the SDK does not know (w:smartTag, and everything
    // below an unknown element) are loaded as OpenXmlUnknownElement, but they hold text like any other.
    private void WalkInline(OpenXmlElement container, bool deleted)
    {
        for (OpenXmlElement? child = container.FirstChild; child is not null; child = child.NextSibling())
        {
            switch (child.LocalName)
            {
                case "r":
                    WalkRun(child, deleted);
                    break;
                case "ins":
                case "moveTo":
                case "smartTag":
                case "customXml":
                case "bdo":
                case "dir":
                case "sdtContent":
                    WalkInline(child, deleted);
                    break;
                case "del":
                case "moveFrom":
                    WalkInline(child, deleted: true);
                    break;
                case "hyperlink":
                    if (!deleted)
                    {
                        (string? relationshipId, string? tooltip) = child is Hyperlink link
                            ? (link.Id?.Value, link.Tooltip?.Value)
                            : (GetAttribute(child, "id", RelationshipsNamespace), GetAttribute(child, "tooltip", WordNamespace));
                        (_hyperlinks ??= []).Add(new ParagraphHyperlink(_hyperlinks.Count, child, relationshipId, tooltip));
                    }

                    WalkInline(child, deleted);
                    break;
                case "fldSimple":
                    if (!deleted)
                    {
                        AddSimpleField(child);
                    }

                    WalkInline(child, deleted);
                    break;
                case "sdt":
                case "AlternateContent":
                    // A content control holds its runs in sdtContent; only Choice of a compatibility block is read.
                    WalkWrapper(child, deleted);
                    break;
            }
        }
    }

    private void WalkWrapper(OpenXmlElement wrapper, bool deleted)
    {
        for (OpenXmlElement? child = wrapper.FirstChild; child is not null; child = child.NextSibling())
        {
            if (child.LocalName is "sdtContent" or "Choice")
            {
                WalkInline(child, deleted);
            }
        }
    }

    private void WalkRun(OpenXmlElement run, bool deleted)
    {
        for (OpenXmlElement? child = run.FirstChild; child is not null; child = child.NextSibling())
        {
            switch (child.LocalName)
            {
                case "t":
                    if (deleted)
                    {
                        AppendDeleted(child, child.InnerText);
                    }
                    else if (_instructionDepth == 0)
                    {
                        AppendText(child, child.InnerText);
                    }

                    break;
                case "delText":
                case "delInstrText":
                    AppendDeleted(child, child.InnerText);
                    break;
                case "instrText":
                    if (!deleted)
                    {
                        AppendFieldCode(child);
                    }

                    break;
                case "fldChar":
                    if (!deleted)
                    {
                        HandleFieldChar(child);
                    }

                    break;
                case "tab":
                case "ptab":
                    AppendSpecial(child, '\t', deleted);
                    break;
                case "br":
                case "cr":
                    AppendSpecial(child, '\n', deleted);
                    break;
                case "noBreakHyphen":
                    AppendSpecial(child, '-', deleted);
                    break;
                case "rPr":
                case "softHyphen":
                case "sym":
                case "lastRenderedPageBreak":
                    break;
                case "ruby":
                    if (!deleted)
                    {
                        WalkRuby(child);
                    }

                    break;
                default:
                    if (!deleted && child.HasChildren)
                    {
                        ScanObjects(child);
                    }

                    break;
            }
        }
    }

    private void WalkRuby(OpenXmlElement ruby)
    {
        for (OpenXmlElement? child = ruby.FirstChild; child is not null; child = child.NextSibling())
        {
            if (child.LocalName is "rt" or "rubyBase")
            {
                WalkInline(child, deleted: false);
            }
        }
    }

    // Finds the drawing objects and the text boxes below a run child (a drawing, a picture, a compatibility block...).
    private void ScanObjects(OpenXmlElement element)
    {
        string name = element.LocalName;
        if (name == "docPr" && element.NamespaceUri == DrawingNamespace)
        {
            (_drawings ??= []).Add(ReadDrawing(element));
            return;
        }

        if (name == "txbxContent" && element.NamespaceUri == WordNamespace)
        {
            (_textBoxes ??= []).Add(element);
            return;
        }

        // The Fallback branch repeats the Choice branch for old readers; reading both would double every text box.
        if (name == "Fallback" && element.NamespaceUri == CompatibilityNamespace)
        {
            return;
        }

        for (OpenXmlElement? child = element.FirstChild; child is not null; child = child.NextSibling())
        {
            ScanObjects(child);
        }
    }

    private static ParagraphDrawing ReadDrawing(OpenXmlElement element)
    {
        if (element is Wp.DocProperties properties)
        {
            return new ParagraphDrawing(element, properties.Description?.Value, properties.Title?.Value);
        }

        return new ParagraphDrawing(element, GetAttribute(element, "descr", string.Empty), GetAttribute(element, "title", string.Empty));
    }

    // The value of an attribute of any element, typed or unknown; null when the attribute is missing.
    internal static string? GetAttribute(OpenXmlElement element, string localName, string namespaceUri)
    {
        if (!element.HasAttributes)
        {
            return null;
        }

        foreach (OpenXmlAttribute attribute in element.GetAttributes())
        {
            if (attribute.LocalName == localName && attribute.NamespaceUri == namespaceUri)
            {
                return attribute.Value;
            }
        }

        return null;
    }

    private void AddSimpleField(OpenXmlElement simple)
    {
        _fields ??= [];
        var field = new ParagraphField(_fields.Count, simple);
        string instruction = (simple is SimpleField typed ? typed.Instruction?.Value : GetAttribute(simple, "instr", WordNamespace)) ?? string.Empty;
        field.Append(instruction, simple, _collectPieces);
        _fields.Add(field);
    }

    private void HandleFieldChar(OpenXmlElement fieldChar)
    {
        string? type = fieldChar is FieldChar typed
            ? (typed.FieldCharType?.HasValue == true ? typed.FieldCharType.InnerText : null)
            : GetAttribute(fieldChar, "fldCharType", WordNamespace);
        if (type == "begin")
        {
            StartComplexField();
        }
        else if (type == "separate")
        {
            if (_openFields is { Count: > 0 } && _openFields[^1] is { InResult: false } top)
            {
                top.InResult = true;
                _instructionDepth--;
            }
        }
        else if (type == "end" && _openFields is { Count: > 0 })
        {
            ParagraphField top = _openFields[^1];
            _openFields.RemoveAt(_openFields.Count - 1);
            if (!top.InResult)
            {
                _instructionDepth--;
            }
        }
    }

    private ParagraphField StartComplexField(bool implicitStart = false)
    {
        _fields ??= [];
        var field = new ParagraphField(_fields.Count, simple: null) { InResult = implicitStart };
        _fields.Add(field);
        (_openFields ??= []).Add(field);

        // Text between begin and separate belongs to the instruction, not to the visible text. A field whose begin is
        // missing is not tracked that closely: its text stays visible, so a malformed file never hides text from the scan.
        if (!implicitStart)
        {
            _instructionDepth++;
        }

        return field;
    }

    private void AppendFieldCode(OpenXmlElement code)
    {
        // An instruction without a begin in this paragraph: its field started in an earlier paragraph. Keep it as a field.
        ParagraphField field = _openFields is { Count: > 0 } ? _openFields[^1] : StartComplexField(implicitStart: true);
        field.Append(code.InnerText, code, _collectPieces);
    }

    private void AppendText(OpenXmlElement element, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        if (_collectPieces)
        {
            (_pieces ??= []).Add(new TextPiece(element, _builder.Length, text.Length));
        }

        _builder.Append(text);
    }

    private void AppendSpecial(OpenXmlElement element, char value, bool deleted)
    {
        if (deleted || _instructionDepth > 0)
        {
            return;
        }

        if (_collectPieces)
        {
            (_pieces ??= []).Add(new TextPiece(element, _builder.Length, 1));
        }

        _builder.Append(value);
    }

    private void AppendDeleted(OpenXmlElement element, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        _deleted ??= new StringBuilder();
        if (_collectPieces)
        {
            (_deletedPieces ??= []).Add(new TextPiece(element, _deleted.Length, text.Length));
        }

        _deleted.Append(text);
    }
}
