namespace Veil.Core.Pipeline;

/// <summary>A fixed text of the batch report: a sheet name, a row label of the summary or a column header.</summary>
public enum ReportLabel
{
    /// <summary>Name of the first sheet, the summary.</summary>
    SummarySheet,

    /// <summary>Name of the second sheet, one row per file.</summary>
    FilesSheet,

    /// <summary>Name of the third sheet, one row per replaced place.</summary>
    LocationsSheet,

    /// <summary>Title at the top of the summary sheet.</summary>
    Title,

    /// <summary>Summary row: when the report was made.</summary>
    CreatedAt,

    /// <summary>Summary row: name of the profile used.</summary>
    Profile,

    /// <summary>Summary row: how long the scan and the export took, in seconds.</summary>
    DurationSeconds,

    /// <summary>Summary row: number of files in the batch.</summary>
    FileCount,

    /// <summary>Summary row: number of files exported.</summary>
    ExportedCount,

    /// <summary>Summary row: number of files that failed.</summary>
    FailedCount,

    /// <summary>Summary row: number of files that were cancelled.</summary>
    CancelledCount,

    /// <summary>Summary row and column: number of different values processed.</summary>
    DistinctValues,

    /// <summary>Summary row and column: number of replacements.</summary>
    Replacements,

    /// <summary>Summary row: number of hidden items removed.</summary>
    MetadataRemoved,

    /// <summary>Title of the summary section that counts by kind of data.</summary>
    KindSection,

    /// <summary>Title of the summary section that counts removed hidden items by group.</summary>
    MetadataSection,

    /// <summary>Title of the summary section that lists the warnings of the job.</summary>
    WarningSection,

    /// <summary>Column: kind of data.</summary>
    Kind,

    /// <summary>Column: group of hidden information.</summary>
    Category,

    /// <summary>Column: a count.</summary>
    Count,

    /// <summary>Files column: the source file.</summary>
    SourceFile,

    /// <summary>Files column: the new file.</summary>
    NewFile,

    /// <summary>Files column: type of the file.</summary>
    FileType,

    /// <summary>Files column: how the export of the file ended.</summary>
    Status,

    /// <summary>Files column: why the file was not exported.</summary>
    Error,

    /// <summary>Files column: findings the user chose to keep.</summary>
    Skipped,

    /// <summary>Files column: findings left alone because they are on the allowlist.</summary>
    Allowed,

    /// <summary>Files column: result of the check of the new file.</summary>
    Verification,

    /// <summary>Files column: sensitive values the check still found.</summary>
    Remaining,

    /// <summary>Files column: kept values the check found again.</summary>
    SkippedFound,

    /// <summary>Files column: hidden items removed from the file.</summary>
    MetadataTotal,

    /// <summary>Files column: size of the new file, in kilobytes.</summary>
    SizeKilobytes,

    /// <summary>Files column: warnings of the file.</summary>
    FileWarnings,

    /// <summary>Locations column: the new file.</summary>
    File,

    /// <summary>Locations column: the place in the document.</summary>
    Location,

    /// <summary>Locations column: the rule that found the value.</summary>
    Rule,

    /// <summary>Locations column: how the value was replaced.</summary>
    Method,
}
