namespace Veil.Core.Documents.Docx;

/// <summary>What a table row is for the column rules.</summary>
internal enum RowRole
{
    /// <summary>A header row, or a row above the header: its cells get no header context and no row values.</summary>
    Header,

    /// <summary>A row below the header: its cells get the header of their column as context.</summary>
    Data,
}

/// <summary>How a cell takes part in a vertical merge (<c>w:vMerge</c>).</summary>
internal enum VerticalMerge
{
    /// <summary>The cell is not merged with the cell above.</summary>
    None,

    /// <summary>The cell starts a vertically merged block.</summary>
    Restart,

    /// <summary>The cell continues the merged block of the cell above (its own text is normally empty).</summary>
    Continue,
}

/// <summary>
/// Finds the header row of one Word table while its rows stream past. The header is the last row of the group of rows
/// marked "repeat as header row" (<c>w:tblHeader</c>) at the start of the table; a table without such a group has its
/// first row as header. Columns are grid columns: the sum of the <c>gridSpan</c> of the cells before. Also carries the
/// text of vertically merged cells down to the cells that continue them.
/// </summary>
internal sealed class TableHeaderTracker
{
    private readonly List<string?> _pendingHeaders = [];
    private readonly List<string?> _merged = [];
    private List<string?> _headers = [];
    private bool _leading = true;
    private bool _rowIsHeader;

    /// <summary>Starts a row; rows are fed in table order.</summary>
    /// <param name="rowIndex">Zero-based row number.</param>
    /// <param name="marked">True when the row has <c>w:trPr/w:tblHeader</c>.</param>
    /// <returns>The role of the row.</returns>
    public RowRole BeginRow(int rowIndex, bool marked)
    {
        // The first row is always a header candidate; a marked row stays one while the marked group is unbroken.
        if (rowIndex == 0)
        {
            _leading = marked;
            _rowIsHeader = true;
        }
        else if (_leading && marked)
        {
            _rowIsHeader = true;
        }
        else
        {
            _leading = false;
            _rowIsHeader = false;
        }

        if (_rowIsHeader)
        {
            _pendingHeaders.Clear();
        }

        return _rowIsHeader ? RowRole.Header : RowRole.Data;
    }

    /// <summary>Records the text of a cell of the current header row; blank text records no header.</summary>
    /// <param name="column">Zero-based first grid column of the cell.</param>
    /// <param name="span">Number of grid columns the cell covers.</param>
    /// <param name="text">The header text.</param>
    public void SetHeader(int column, int span, string text)
    {
        if (!_rowIsHeader || string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        string trimmed = text.Trim();
        for (int i = 0; i < span; i++)
        {
            Set(_pendingHeaders, column + i, trimmed);
        }
    }

    /// <summary>Ends the current row; the last header row seen becomes the header.</summary>
    public void EndRow()
    {
        if (_rowIsHeader)
        {
            _headers = [.. _pendingHeaders];
        }
    }

    /// <summary>The header text of a grid column, or null when the column has none (or the table has no header yet).</summary>
    /// <param name="column">Zero-based grid column.</param>
    public string? GetHeader(int column) => (uint)column < (uint)_headers.Count ? _headers[column] : null;

    /// <summary>
    /// Applies the vertical merge rule to a cell: a cell that continues a merged block has the text of the cell that
    /// started it. Cells that are not merged forget any block above them.
    /// </summary>
    /// <param name="column">Zero-based first grid column of the cell.</param>
    /// <param name="span">Number of grid columns the cell covers.</param>
    /// <param name="merge">How the cell takes part in a vertical merge.</param>
    /// <param name="ownText">The text of the cell itself.</param>
    /// <returns>The text to use as the value of the cell.</returns>
    public string? ResolveMergedText(int column, int span, VerticalMerge merge, string ownText)
    {
        switch (merge)
        {
            case VerticalMerge.Continue:
                return (uint)column < (uint)_merged.Count ? _merged[column] : null;
            case VerticalMerge.Restart:
                for (int i = 0; i < span; i++)
                {
                    Set(_merged, column + i, ownText);
                }

                return ownText;
            default:
                for (int i = 0; i < span && column + i < _merged.Count; i++)
                {
                    _merged[column + i] = null;
                }

                return ownText;
        }
    }

    private static void Set(List<string?> list, int index, string? value)
    {
        while (list.Count <= index)
        {
            list.Add(null);
        }

        list[index] = value;
    }
}
