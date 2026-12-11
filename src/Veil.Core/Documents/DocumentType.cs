namespace Veil.Core.Documents;

/// <summary>Kind of document a handler can read.</summary>
/// <remarks>Not named <c>DocumentFormat</c> because that clashes with the Open XML SDK namespace.</remarks>
public enum DocumentType
{
    /// <summary>Word document (.docx).</summary>
    Docx,

    /// <summary>Excel workbook (.xlsx).</summary>
    Xlsx,

    /// <summary>Legacy Excel workbook (.xls), converted to .xlsx before processing.</summary>
    Xls,

    /// <summary>Plain text held in memory.</summary>
    PlainText,
}
