namespace Veil.Core.Documents.Xls;

/// <summary>What the batch report needs to know after an .xls file was written out as .xlsx.</summary>
/// <param name="Lost">The parts of the .xls file that the .xlsx copy does not keep.</param>
public sealed record XlsApplyReport(XlsLostContent Lost);
