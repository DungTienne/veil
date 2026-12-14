namespace Veil.Core.Model;

/// <summary>Why a detector reported a finding. The flags combine; they are shown to the user in the review screen.</summary>
[Flags]
public enum FindingEvidence
{
    /// <summary>No reason is known (a finding that was not built by a detector).</summary>
    None = 0,

    /// <summary>The value has the format of its kind (for example a Vietnamese mobile number or a well-formed email).</summary>
    Format = 1,

    /// <summary>A context keyword (for example "SĐT") stands just before the value in the same text.</summary>
    ContextKeyword = 2,

    /// <summary>A context keyword stands in the column header or in the paragraph before the value.</summary>
    ColumnHeader = 4,

    /// <summary>A rule written by the user selected the value.</summary>
    CustomRule = 8,
}
