namespace Veil.Core.Model;

/// <summary>Which text of a paragraph (or of its objects) a Word segment holds.</summary>
public enum DocxContent
{
    /// <summary>The visible text of the paragraph, split runs joined.</summary>
    Paragraph,

    /// <summary>The text of the paragraph that was deleted with tracked changes (it is removed from the output).</summary>
    DeletedText,

    /// <summary>The instruction of a field, for example <c>HYPERLINK "mailto:..."</c>.</summary>
    FieldCode,

    /// <summary>The external target of a hyperlink (mailto:, tel:, http:, https:).</summary>
    HyperlinkTarget,

    /// <summary>The tooltip of a hyperlink.</summary>
    HyperlinkTooltip,

    /// <summary>The alternative text description of a picture, shape or other drawing object.</summary>
    AltDescription,

    /// <summary>The alternative text title of a picture, shape or other drawing object.</summary>
    AltTitle,
}
