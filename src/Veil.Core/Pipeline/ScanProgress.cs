namespace Veil.Core.Pipeline;

/// <summary>A progress report of one file of a batch scan.</summary>
/// <param name="FileIndex">Position of the file in the list given to the scan.</param>
/// <param name="State">The state the file has just reached.</param>
/// <param name="SheetsDone">Sheets of the file that are finished (workbooks only, otherwise 0).</param>
/// <param name="SheetsTotal">Sheets of the file (workbooks scanned by sheet only; 0 when not known).</param>
/// <param name="CurrentSheetName">Name of the sheet that was finished by this report, or null.</param>
/// <param name="FindingsSoFar">Findings found so far in this file.</param>
/// <param name="Result">The result of the file, set when it reaches a final state (scanned, failed or cancelled).</param>
public sealed record ScanProgress(
    int FileIndex,
    FileScanState State,
    int SheetsDone,
    int SheetsTotal,
    string? CurrentSheetName,
    int FindingsSoFar,
    FileScanResult? Result = null);
