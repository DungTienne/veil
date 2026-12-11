namespace Veil.Core.Documents.Xlsx;

/// <summary>
/// Finds the header row of a sheet while its rows stream past. The header is the first row among the first
/// <see cref="MaxHeaderRow"/> rows that has at least two text cells and no numeric cell. Cells below it get the
/// text of their column header as context; rows above it and the header itself get none.
/// </summary>
internal sealed class HeaderRowTracker
{
    /// <summary>The header is searched in the rows 1 to this number.</summary>
    public const int MaxHeaderRow = 10;

    private const int MinTextCells = 2;

    private readonly List<KeyValuePair<int, string>> _candidateTexts = [];
    private string?[] _headers = [];
    private int _headerRow;
    private int _candidateRow;
    private int _numericCount;

    /// <summary>True once the header row has been found.</summary>
    public bool Found => _headerRow > 0;

    /// <summary>One-based number of the header row, or 0 when there is none (yet).</summary>
    public int HeaderRow => _headerRow;

    /// <summary>Starts a row; rows are fed in file order.</summary>
    /// <param name="rowNumber">One-based row number.</param>
    public void BeginRow(int rowNumber)
    {
        _candidateTexts.Clear();
        _numericCount = 0;
        _candidateRow = Found || rowNumber > MaxHeaderRow ? 0 : rowNumber;
    }

    /// <summary>Records a text cell of the current row.</summary>
    /// <param name="columnIndex">Zero-based column index.</param>
    /// <param name="text">The cell text.</param>
    public void ObserveText(int columnIndex, string text)
    {
        if (_candidateRow > 0 && !string.IsNullOrWhiteSpace(text))
        {
            _candidateTexts.Add(new KeyValuePair<int, string>(columnIndex, text));
        }
    }

    /// <summary>Records a numeric (not date, not formula) cell of the current row.</summary>
    public void ObserveNumeric()
    {
        if (_candidateRow > 0)
        {
            _numericCount++;
        }
    }

    /// <summary>Ends the current row and decides whether it is the header.</summary>
    public void EndRow()
    {
        if (_candidateRow == 0 || _candidateTexts.Count < MinTextCells || _numericCount > 0)
        {
            return;
        }

        int width = 0;
        foreach (KeyValuePair<int, string> cell in _candidateTexts)
        {
            width = Math.Max(width, cell.Key + 1);
        }

        _headers = new string?[width];
        foreach (KeyValuePair<int, string> cell in _candidateTexts)
        {
            _headers[cell.Key] = cell.Value;
        }

        _headerRow = _candidateRow;
        _candidateRow = 0;
        _candidateTexts.Clear();
    }

    /// <summary>The header text to use as context for a cell, or null.</summary>
    /// <param name="rowNumber">One-based row of the cell.</param>
    /// <param name="columnIndex">Zero-based column of the cell.</param>
    public string? GetContext(int rowNumber, int columnIndex) =>
        Found && rowNumber > _headerRow && (uint)columnIndex < (uint)_headers.Length ? _headers[columnIndex] : null;
}
