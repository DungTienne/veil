namespace Veil.Core.Documents.Xls;

/// <summary>What the batch report needs to know after an .xls file was written out as .xlsx.</summary>
/// <param name="Lost">The parts of the .xls file that the .xlsx copy does not keep.</param>
/// <param name="ShownRowsAndColumns">Number of hidden rows and columns that were shown while the sheets were written; 0 unless the caller asked for it.</param>
public sealed record XlsApplyReport(XlsLostContent Lost, int ShownRowsAndColumns = 0);
