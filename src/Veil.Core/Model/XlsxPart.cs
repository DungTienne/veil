namespace Veil.Core.Model;

/// <summary>The kind of place inside an Excel workbook that a piece of text lives in.</summary>
public enum XlsxPart
{
    /// <summary>The value of a cell: shared, inline or rich text, or the stored number of a numeric cell.</summary>
    Cell,

    /// <summary>A string literal inside a cell formula.</summary>
    Formula,

    /// <summary>A note (legacy comment) attached to a cell.</summary>
    Note,

    /// <summary>A threaded comment attached to a cell.</summary>
    ThreadedComment,

    /// <summary>One header or footer string of the page setup.</summary>
    HeaderFooter,

    /// <summary>A text paragraph inside a drawing shape or text box of the sheet.</summary>
    Drawing,

    /// <summary>A text paragraph of a chart (title, axis title, rich text label, text box inside the chart).</summary>
    Chart,

    /// <summary>The literal list of a data validation (drop-down) rule.</summary>
    DataValidation,

    /// <summary>
    /// A part of a hyperlink: its external target (mailto:, tel:, http:, https:), its tooltip, or its display text
    /// when that differs from the text of the cell.
    /// </summary>
    Hyperlink,

    /// <summary>The alternative text (description or title) of a picture, shape or other object of a drawing.</summary>
    AltText,

    /// <summary>A text paragraph of a SmartArt graphic of the sheet.</summary>
    SmartArt,
}
