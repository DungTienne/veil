using Veil.Core.Detection;
using Veil.Core.Documents;
using Veil.Core.Metadata;
using Veil.Core.Model;

namespace Veil.Core.Pipeline;

/// <summary>
/// Every text the report writer needs, so that Core holds no text for people. The App implements it from its resources
/// (Vietnamese). Every method returns a non-empty text for every value. It must not be given or return a value found in a
/// document: it only names kinds, places and codes.
/// </summary>
public interface IReportText
{
    /// <summary>A fixed text: a sheet name, a row label or a column header.</summary>
    /// <param name="label">Which text.</param>
    string Label(ReportLabel label);

    /// <summary>The name of a kind of data.</summary>
    /// <param name="kind">The kind.</param>
    string Kind(FindingKind kind);

    /// <summary>The name of a redaction method.</summary>
    /// <param name="method">The method.</param>
    string Method(RedactionMethod method);

    /// <summary>The name of a file type.</summary>
    /// <param name="type">The type.</param>
    string FileType(DocumentType type);

    /// <summary>How the export of a file ended.</summary>
    /// <param name="status">The status.</param>
    string FileStatus(FileExportStatus status);

    /// <summary>Why a file was not exported.</summary>
    /// <param name="code">The error code.</param>
    string FileError(FileErrorCode code);

    /// <summary>The result of the check of an exported file.</summary>
    /// <param name="status">The status.</param>
    string VerificationState(VerificationStatus status);

    /// <summary>The name of a group of hidden information.</summary>
    /// <param name="category">The group.</param>
    string MetadataGroup(MetadataCategory category);

    /// <summary>Why a rule is invalid.</summary>
    /// <param name="reason">The reason.</param>
    string RuleError(CustomRuleError reason);

    /// <summary>A warning as one sentence, with its subject and count put in.</summary>
    /// <param name="warning">The warning.</param>
    string FormatWarning(ReportWarning warning);

    /// <summary>A place in a document as people read it, for example <c>Sheet3!B120</c> or <c>Đoạn 15</c>. Numbers are one-based.</summary>
    /// <param name="location">The location.</param>
    string FormatLocation(Location location);
}
