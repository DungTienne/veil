namespace Veil.Core.Model;

/// <summary>The kind of story or part inside a Word document that a piece of text lives in.</summary>
public enum DocxPart
{
    /// <summary>The main document body (paragraphs, tables, text boxes, content controls).</summary>
    Body,

    /// <summary>A page header.</summary>
    Header,

    /// <summary>A page footer.</summary>
    Footer,

    /// <summary>A footnote.</summary>
    Footnote,

    /// <summary>An endnote.</summary>
    Endnote,

    /// <summary>A comment.</summary>
    Comment,

    /// <summary>The glossary document (building blocks).</summary>
    Glossary,

    /// <summary>A paragraph of a chart (title, axis title, rich text label, text box inside the chart).</summary>
    Chart,

    /// <summary>A paragraph of a SmartArt graphic.</summary>
    SmartArt,

    /// <summary>A text node of a custom XML part.</summary>
    CustomXml,
}
