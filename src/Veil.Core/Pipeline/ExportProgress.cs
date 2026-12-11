namespace Veil.Core.Pipeline;

/// <summary>A progress report of one file of an export.</summary>
/// <param name="FileIndex">Position of the file in <see cref="ExportRequest.Items"/>.</param>
/// <param name="Phase">The phase the file has just reached.</param>
/// <param name="Result">The result of the file, set when the phase is <see cref="FileExportPhase.Done"/>.</param>
public sealed record ExportProgress(int FileIndex, FileExportPhase Phase, FileExportResult? Result = null);
