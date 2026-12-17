using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Veil.App.Resources;
using Veil.Core.Detection;
using Veil.Core.Documents;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;

namespace Veil.App.Services;

/// <summary>The texts of the batch report (Vietnamese, from <c>Strings.resx</c>) and the formatting of places for people.</summary>
public sealed partial class ReportText : IReportText
{
    private static readonly CompositeFormat _warningInvalidRuleFormat = CompositeFormat.Parse(Strings.Report_Warning_InvalidRule_Format);
    private static readonly CompositeFormat _warningRuleTimedOutFormat = CompositeFormat.Parse(Strings.Report_Warning_RuleTimedOut_Format);
    private static readonly CompositeFormat _warningSheetWithoutHeaderFormat = CompositeFormat.Parse(Strings.Report_Warning_SheetWithoutHeader_Format);
    private static readonly CompositeFormat _warningXlsLostFormulasFormat = CompositeFormat.Parse(Strings.Report_Warning_XlsLostFormulas_Format);
    private static readonly CompositeFormat _warningXlsLostCommentsFormat = CompositeFormat.Parse(Strings.Report_Warning_XlsLostComments_Format);
    private static readonly CompositeFormat _warningXlsLostDrawingObjectsFormat = CompositeFormat.Parse(Strings.Report_Warning_XlsLostDrawingObjects_Format);
    private static readonly CompositeFormat _warningXlsLostHyperlinksFormat = CompositeFormat.Parse(Strings.Report_Warning_XlsLostHyperlinks_Format);
    private static readonly CompositeFormat _warningXlsLostDataValidationsFormat = CompositeFormat.Parse(Strings.Report_Warning_XlsLostDataValidations_Format);
    private static readonly CompositeFormat _warningXlsLostDefinedNamesFormat = CompositeFormat.Parse(Strings.Report_Warning_XlsLostDefinedNames_Format);
    private static readonly CompositeFormat _warningXlsLostChartSheetsFormat = CompositeFormat.Parse(Strings.Report_Warning_XlsLostChartSheets_Format);
    private static readonly CompositeFormat _warningDocxAcceptedRevisionsFormat = CompositeFormat.Parse(Strings.Report_Warning_DocxAcceptedRevisions_Format);
    private static readonly CompositeFormat _warningDocxRemovedChartWorkbooksFormat = CompositeFormat.Parse(Strings.Report_Warning_DocxRemovedChartWorkbooks_Format);
    private static readonly CompositeFormat _warningDocxRemovedEmbeddedObjectsFormat = CompositeFormat.Parse(Strings.Report_Warning_DocxRemovedEmbeddedObjects_Format);
    private static readonly CompositeFormat _warningXlsxRemovedPivotTableFormat = CompositeFormat.Parse(Strings.Report_Warning_XlsxRemovedPivotTable_Format);
    private static readonly CompositeFormat _warningXlsxRemovedChartWorkbooksFormat = CompositeFormat.Parse(Strings.Report_Warning_XlsxRemovedChartWorkbooks_Format);
    private static readonly CompositeFormat _lineFormat = CompositeFormat.Parse(Strings.Report_Location_Line_Format);
    private static readonly CompositeFormat _sheetCellFormat = CompositeFormat.Parse(Strings.Report_Location_SheetCell_Format);
    private static readonly CompositeFormat _tableCellFormat = CompositeFormat.Parse(Strings.Report_Location_TableCell_Format);
    private static readonly CompositeFormat _formulaFormat = CompositeFormat.Parse(Strings.Report_Location_Formula_Format);
    private static readonly CompositeFormat _threadedCommentFormat = CompositeFormat.Parse(Strings.Report_Location_ThreadedComment_Format);
    private static readonly CompositeFormat _drawingFormat = CompositeFormat.Parse(Strings.Report_Location_Drawing_Format);
    private static readonly CompositeFormat _xlsxChartFormat = CompositeFormat.Parse(Strings.Report_Location_XlsxChart_Format);
    private static readonly CompositeFormat _dataValidationFormat = CompositeFormat.Parse(Strings.Report_Location_DataValidation_Format);
    private static readonly CompositeFormat _xlsxSmartArtFormat = CompositeFormat.Parse(Strings.Report_Location_XlsxSmartArt_Format);
    private static readonly CompositeFormat _xmlNodeFormat = CompositeFormat.Parse(Strings.Report_Location_XmlNode_Format);
    private static readonly CompositeFormat _paragraphFormat = CompositeFormat.Parse(Strings.Report_Location_Paragraph_Format);
    private static readonly CompositeFormat _footnoteFormat = CompositeFormat.Parse(Strings.Report_Location_Footnote_Format);
    private static readonly CompositeFormat _endnoteFormat = CompositeFormat.Parse(Strings.Report_Location_Endnote_Format);
    private static readonly CompositeFormat _commentFormat = CompositeFormat.Parse(Strings.Report_Location_Comment_Format);
    private static readonly CompositeFormat _docxChartFormat = CompositeFormat.Parse(Strings.Report_Location_DocxChart_Format);
    private static readonly CompositeFormat _docxSmartArtFormat = CompositeFormat.Parse(Strings.Report_Location_DocxSmartArt_Format);
    private static readonly CompositeFormat _customXmlFormat = CompositeFormat.Parse(Strings.Report_Location_CustomXml_Format);
    private static readonly CompositeFormat _headerFormat = CompositeFormat.Parse(Strings.Report_Location_Header_Format);
    private static readonly CompositeFormat _footerFormat = CompositeFormat.Parse(Strings.Report_Location_Footer_Format);

    private const int HeaderFooterRegionCount = 3;
    private const int HyperlinkPartCount = 3;
    private const int AltTextPartCount = 2;
    private const int DocxHeaderTypeCount = 3;

    /// <inheritdoc />
    public string Label(ReportLabel label) => label switch
    {
        ReportLabel.SummarySheet => Strings.Report_SummarySheet_Name,
        ReportLabel.FilesSheet => Strings.Report_FilesSheet_Name,
        ReportLabel.LocationsSheet => Strings.Report_LocationsSheet_Name,
        ReportLabel.Title => Strings.Report_Title_Text,
        ReportLabel.CreatedAt => Strings.Report_CreatedAt_Label,
        ReportLabel.Profile => Strings.Report_Profile_Label,
        ReportLabel.DurationSeconds => Strings.Report_Duration_Label,
        ReportLabel.FileCount => Strings.Report_FileCount_Label,
        ReportLabel.ExportedCount => Strings.Report_ExportedCount_Label,
        ReportLabel.FailedCount => Strings.Report_FailedCount_Label,
        ReportLabel.CancelledCount => Strings.Report_CancelledCount_Label,
        ReportLabel.DistinctValues => Strings.Report_DistinctValues_Label,
        ReportLabel.Replacements => Strings.Report_Replacements_Label,
        ReportLabel.MetadataRemoved => Strings.Report_MetadataRemoved_Label,
        ReportLabel.KindSection => Strings.Report_KindSection_Title,
        ReportLabel.MetadataSection => Strings.Report_MetadataSection_Title,
        ReportLabel.WarningSection => Strings.Report_WarningSection_Title,
        ReportLabel.Kind => Strings.Report_Kind_Header,
        ReportLabel.Category => Strings.Report_Category_Header,
        ReportLabel.Count => Strings.Report_Count_Header,
        ReportLabel.SourceFile => Strings.Report_SourceFile_Header,
        ReportLabel.NewFile => Strings.Report_NewFile_Header,
        ReportLabel.FileType => Strings.Report_FileType_Header,
        ReportLabel.Status => Strings.Report_Status_Header,
        ReportLabel.Error => Strings.Report_Error_Header,
        ReportLabel.Skipped => Strings.Report_Skipped_Header,
        ReportLabel.Allowed => Strings.Report_Allowed_Header,
        ReportLabel.Verification => Strings.Report_Verification_Header,
        ReportLabel.Remaining => Strings.Report_Remaining_Header,
        ReportLabel.SkippedFound => Strings.Report_SkippedFound_Header,
        ReportLabel.MetadataTotal => Strings.Report_MetadataTotal_Header,
        ReportLabel.SizeKilobytes => Strings.Report_Size_Header,
        ReportLabel.FileWarnings => Strings.Report_FileWarnings_Header,
        ReportLabel.File => Strings.Report_File_Header,
        ReportLabel.Location => Strings.Report_Location_Header,
        ReportLabel.Rule => Strings.Report_Rule_Header,
        ReportLabel.Method => Strings.Report_Method_Header,
        _ => throw new ArgumentOutOfRangeException(nameof(label), label, null),
    };

    /// <inheritdoc />
    public string Kind(FindingKind kind) => kind switch
    {
        FindingKind.Phone => Strings.Kind_Phone_Name,
        FindingKind.Email => Strings.Kind_Email_Name,
        FindingKind.CitizenId => Strings.Kind_CitizenId_Name,
        FindingKind.LegacyId => Strings.Kind_LegacyId_Name,
        FindingKind.BankAccount => Strings.Kind_BankAccount_Name,
        FindingKind.PaymentCard => Strings.Kind_PaymentCard_Name,
        FindingKind.TaxCode => Strings.Kind_TaxCode_Name,
        FindingKind.Passport => Strings.Kind_Passport_Name,
        FindingKind.SocialInsurance => Strings.Kind_SocialInsurance_Name,
        FindingKind.HealthInsurance => Strings.Kind_HealthInsurance_Name,
        FindingKind.DriverLicense => Strings.Kind_DriverLicense_Name,
        FindingKind.DateOfBirth => Strings.Kind_DateOfBirth_Name,
        FindingKind.LicensePlate => Strings.Kind_LicensePlate_Name,
        FindingKind.IpAddress => Strings.Kind_IpAddress_Name,
        FindingKind.MacAddress => Strings.Kind_MacAddress_Name,
        FindingKind.Secret => Strings.Kind_Secret_Name,
        FindingKind.Custom => Strings.Kind_Custom_Name,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <inheritdoc />
    public string Method(RedactionMethod method) => method switch
    {
        RedactionMethod.Remove => Strings.Profile_Method_Remove_Text,
        RedactionMethod.MaskAll => Strings.Profile_Method_MaskAll_Text,
        RedactionMethod.MaskPartial => Strings.Profile_Method_MaskPartial_Text,
        RedactionMethod.Label => Strings.Profile_Method_Label_Text,
        RedactionMethod.Pseudonym => Strings.Profile_Method_Pseudonym_Text,
        RedactionMethod.Fake => Strings.Profile_Method_Fake_Text,
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, null),
    };

    /// <inheritdoc />
    public string FileType(DocumentType type) => type switch
    {
        DocumentType.Docx => Strings.Report_FileType_Docx_Text,
        DocumentType.Xlsx => Strings.Report_FileType_Xlsx_Text,
        DocumentType.Xls => Strings.Report_FileType_Xls_Text,
        DocumentType.PlainText => Strings.Report_FileType_PlainText_Text,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    /// <inheritdoc />
    public string FileStatus(FileExportStatus status) => status switch
    {
        FileExportStatus.Exported => Strings.Report_Status_Exported_Text,
        FileExportStatus.Failed => Strings.Report_Status_Failed_Text,
        FileExportStatus.Cancelled => Strings.Report_Status_Cancelled_Text,
        FileExportStatus.Skipped => Strings.Report_Status_Skipped_Text,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    /// <inheritdoc />
    public string FileError(FileErrorCode code) => code switch
    {
        FileErrorCode.PasswordProtected => Strings.Report_Error_PasswordProtected_Text,
        FileErrorCode.Locked => Strings.Report_Error_Locked_Text,
        FileErrorCode.Corrupted => Strings.Report_Error_Corrupted_Text,
        FileErrorCode.UnsupportedFormat => Strings.Report_Error_UnsupportedFormat_Text,
        FileErrorCode.OutputNotWritable => Strings.Report_Error_OutputNotWritable_Text,
        FileErrorCode.Cancelled => Strings.Report_Error_Cancelled_Text,
        FileErrorCode.NotFound => Strings.Report_Error_NotFound_Text,
        FileErrorCode.SourceChanged => Strings.Report_Error_SourceChanged_Text,
        FileErrorCode.OutputSameAsSource => Strings.Report_Error_OutputSameAsSource_Text,
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, null),
    };

    /// <inheritdoc />
    public string VerificationState(VerificationStatus status) => status switch
    {
        VerificationStatus.NotRun => Strings.Report_Verification_NotRun_Text,
        VerificationStatus.Clean => Strings.Report_Verification_Clean_Text,
        VerificationStatus.Remaining => Strings.Report_Verification_Remaining_Text,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    /// <inheritdoc />
    public string MetadataGroup(MetadataCategory category) => category switch
    {
        MetadataCategory.Authors => Strings.Report_Metadata_Authors_Text,
        MetadataCategory.CompanyManager => Strings.Report_Metadata_CompanyManager_Text,
        MetadataCategory.Comments => Strings.Report_Metadata_Comments_Text,
        MetadataCategory.CustomProperties => Strings.Report_Metadata_CustomProperties_Text,
        MetadataCategory.HiddenSheets => Strings.Report_Metadata_HiddenSheets_Text,
        MetadataCategory.Thumbnail => Strings.Report_Metadata_Thumbnail_Text,
        MetadataCategory.RevisionLog => Strings.Report_Metadata_RevisionLog_Text,
        MetadataCategory.DocumentInfo => Strings.Report_Metadata_DocumentInfo_Text,
        MetadataCategory.Paths => Strings.Report_Metadata_Paths_Text,
        MetadataCategory.DatesAndHistory => Strings.Report_Metadata_DatesAndHistory_Text,
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };

    /// <inheritdoc />
    public string RuleError(CustomRuleError reason) => reason switch
    {
        CustomRuleError.None => Strings.Report_RuleError_None_Text,
        CustomRuleError.NoValues => Strings.Report_RuleError_NoValues_Text,
        CustomRuleError.EmptyPattern => Strings.Report_RuleError_EmptyPattern_Text,
        CustomRuleError.InvalidRegex => Strings.Report_RuleError_InvalidRegex_Text,
        CustomRuleError.InvalidWordCount => Strings.Report_RuleError_InvalidWordCount_Text,
        CustomRuleError.NoLabels => Strings.Report_RuleError_NoLabels_Text,
        CustomRuleError.NoColumnHeader => Strings.Report_RuleError_NoColumnHeader_Text,
        CustomRuleError.NoConditionValue => Strings.Report_RuleError_NoConditionValue_Text,
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
    };

    /// <inheritdoc />
    public string FormatWarning(ReportWarning warning)
    {
        ArgumentNullException.ThrowIfNull(warning);

        // The subject is a rule id or a sheet name; a count without a subject is the number of items.
        string subject = warning.Subject ?? string.Empty;
        string count = warning.Count.ToString(CultureInfo.CurrentCulture);
        return warning.Kind switch
        {
            ReportWarningKind.InvalidRule => string.Format(CultureInfo.CurrentCulture, _warningInvalidRuleFormat, subject, RuleError(warning.RuleError)),
            ReportWarningKind.RuleTimedOut => string.Format(CultureInfo.CurrentCulture, _warningRuleTimedOutFormat, subject),
            ReportWarningKind.SheetWithoutHeader => string.Format(CultureInfo.CurrentCulture, _warningSheetWithoutHeaderFormat, subject),
            ReportWarningKind.XlsLostUnknown => Strings.Report_Warning_XlsLostUnknown_Text,
            ReportWarningKind.XlsLostFormulas => string.Format(CultureInfo.CurrentCulture, _warningXlsLostFormulasFormat, count),
            ReportWarningKind.XlsLostComments => string.Format(CultureInfo.CurrentCulture, _warningXlsLostCommentsFormat, count),
            ReportWarningKind.XlsLostDrawingObjects => string.Format(CultureInfo.CurrentCulture, _warningXlsLostDrawingObjectsFormat, count),
            ReportWarningKind.XlsLostHyperlinks => string.Format(CultureInfo.CurrentCulture, _warningXlsLostHyperlinksFormat, count),
            ReportWarningKind.XlsLostDataValidations => string.Format(CultureInfo.CurrentCulture, _warningXlsLostDataValidationsFormat, count),
            ReportWarningKind.XlsLostDefinedNames => string.Format(CultureInfo.CurrentCulture, _warningXlsLostDefinedNamesFormat, count),
            ReportWarningKind.XlsLostChartSheets => string.Format(CultureInfo.CurrentCulture, _warningXlsLostChartSheetsFormat, count),
            ReportWarningKind.XlsLostMacros => Strings.Report_Warning_XlsLostMacros_Text,
            ReportWarningKind.DocxAcceptedRevisions => string.Format(CultureInfo.CurrentCulture, _warningDocxAcceptedRevisionsFormat, count),
            ReportWarningKind.DocxChartsRedrawn => Strings.Report_Warning_DocxChartsRedrawn_Text,
            ReportWarningKind.DocxRemovedChartWorkbooks => string.Format(CultureInfo.CurrentCulture, _warningDocxRemovedChartWorkbooksFormat, count),
            ReportWarningKind.DocxRemovedEmbeddedObjects => string.Format(CultureInfo.CurrentCulture, _warningDocxRemovedEmbeddedObjectsFormat, count),
            ReportWarningKind.XlsxRemovedPivotTable => string.Format(CultureInfo.CurrentCulture, _warningXlsxRemovedPivotTableFormat, subject),
            ReportWarningKind.XlsxPivotTablesRefreshed => Strings.Report_Warning_XlsxPivotTablesRefreshed_Text,
            ReportWarningKind.XlsxChartsRedrawn => Strings.Report_Warning_XlsxChartsRedrawn_Text,
            ReportWarningKind.XlsxRemovedChartWorkbooks => string.Format(CultureInfo.CurrentCulture, _warningXlsxRemovedChartWorkbooksFormat, count),
            ReportWarningKind.XlsxExternalLinksCleared => Strings.Report_Warning_XlsxExternalLinksCleared_Text,
            _ => throw new ArgumentOutOfRangeException(nameof(warning), warning.Kind, null),
        };
    }

    /// <inheritdoc />
    public string FormatLocation(Location location)
    {
        ArgumentNullException.ThrowIfNull(location);

        return location switch
        {
            TextLocation text => string.Format(CultureInfo.CurrentCulture, _lineFormat, text.SegmentIndex + 1),
            XlsxLocation xlsx => FormatXlsx(xlsx),
            DocxLocation docx => FormatDocx(docx),
            _ => Strings.Report_Location_Unknown_Text,
        };
    }

    /// <summary>Writes a sheet name the way Excel does in a reference: quoted, with inner quotes doubled, when it needs quotes.</summary>
    /// <param name="sheetName">The name of the sheet.</param>
    /// <returns>The name, quoted when it holds a space or another character that is not a letter, a digit or an underscore, starts with a digit, or looks like a cell reference.</returns>
    internal static string QuoteSheetName(string sheetName)
    {
        ArgumentNullException.ThrowIfNull(sheetName);

        return NeedsQuotes(sheetName) ? "'" + sheetName.Replace("'", "''", StringComparison.Ordinal) + "'" : sheetName;
    }

    private static bool NeedsQuotes(string name)
    {
        if (name.Length == 0 || char.IsDigit(name[0]))
        {
            return true;
        }

        foreach (char character in name)
        {
            if (!char.IsLetterOrDigit(character) && character != '_')
            {
                return true;
            }
        }

        // "A1", "XFD1048576" and "R1C1" would be read as a cell; "R" and "C" alone as a row or a column.
        return CellLikeName().IsMatch(name);
    }

    [GeneratedRegex(@"^(?:[A-Za-z]{1,3}\d+|[Rr]\d*[Cc]\d*|[RrCc])$", RegexOptions.CultureInvariant)]
    private static partial Regex CellLikeName();

    private static string FormatXlsx(XlsxLocation location)
    {
        string primary = location.CellReference is { Length: > 0 } reference
            ? string.Format(CultureInfo.CurrentCulture, _sheetCellFormat, QuoteSheetName(location.SheetName), reference)
            : location.SheetName;
        string? detail = location.Part switch
        {
            XlsxPart.Cell => null,
            XlsxPart.Formula => Format(_formulaFormat, location.Index + 1),
            XlsxPart.Note => Strings.Report_Location_Note_Text,
            XlsxPart.ThreadedComment => Format(_threadedCommentFormat, location.Index + 1),
            XlsxPart.HeaderFooter => FormatHeaderFooter(location.Index),
            XlsxPart.Drawing => Format(_drawingFormat, location.Index + 1),
            XlsxPart.Chart => Format(_xlsxChartFormat, location.Index + 1),
            XlsxPart.DataValidation => Format(_dataValidationFormat, location.Index + 1),
            XlsxPart.Hyperlink => FormatHyperlinkPart(location.Index % HyperlinkPartCount),
            XlsxPart.AltText => location.Index % AltTextPartCount == 0 ? Strings.Report_Location_AltDescription_Text : Strings.Report_Location_AltTitle_Text,
            XlsxPart.SmartArt => Format(_xlsxSmartArtFormat, location.Index + 1),
            _ => null,
        };
        return Join(primary, detail);
    }

    // Index is 3 * slot + region; slot 0 odd header, 1 odd footer, 2 even header, 3 even footer, 4 first header, 5 first footer.
    private static string? FormatHeaderFooter(int index)
    {
        string? slot = (index / HeaderFooterRegionCount) switch
        {
            0 => Strings.Report_Location_Slot_OddHeader_Text,
            1 => Strings.Report_Location_Slot_OddFooter_Text,
            2 => Strings.Report_Location_Slot_EvenHeader_Text,
            3 => Strings.Report_Location_Slot_EvenFooter_Text,
            4 => Strings.Report_Location_Slot_FirstHeader_Text,
            5 => Strings.Report_Location_Slot_FirstFooter_Text,
            _ => null,
        };
        string? region = (index % HeaderFooterRegionCount) switch
        {
            0 => Strings.Report_Location_Region_Left_Text,
            1 => Strings.Report_Location_Region_Center_Text,
            _ => Strings.Report_Location_Region_Right_Text,
        };
        return Join(slot, region);
    }

    // Index is 3 * ordinal + kind: 0 the external target, 1 the tooltip, 2 the display text.
    private static string FormatHyperlinkPart(int kind) => kind switch
    {
        0 => Strings.Report_Location_HyperlinkTarget_Text,
        1 => Strings.Report_Location_HyperlinkTooltip_Text,
        _ => Strings.Report_Location_HyperlinkDisplay_Text,
    };

    private static string FormatDocx(DocxLocation location)
    {
        bool isStory = location.Part is not (DocxPart.Chart or DocxPart.SmartArt or DocxPart.CustomXml);
        string? paragraph = location.Part == DocxPart.CustomXml
            ? Format(_xmlNodeFormat, location.Paragraph + 1)
            : Format(_paragraphFormat, location.Paragraph + 1);
        string? cell = location.Cell is { } tableCell
            ? string.Format(CultureInfo.CurrentCulture, _tableCellFormat, tableCell.Table + 1, tableCell.Row + 1, tableCell.Column + 1)
            : null;
        string? textBox = location.InTextBox ? Strings.Report_Location_TextBox_Text : null;

        // A chart, a SmartArt or a custom XML part has no table cell or text box of its own.
        return Join(FormatDocxPart(location), paragraph, isStory ? cell : null, isStory ? textBox : null, FormatDocxContent(location.Content));
    }

    private static string FormatDocxPart(DocxLocation location)
    {
        int number = location.PartIndex + 1;
        return location.Part switch
        {
            DocxPart.Body => Strings.Report_Location_Body_Text,
            DocxPart.Header => FormatHeaderOrFooter(_headerFormat, location.PartIndex),
            DocxPart.Footer => FormatHeaderOrFooter(_footerFormat, location.PartIndex),

            // Footnotes and endnotes are named by their id in the file, not by their position.
            DocxPart.Footnote => Format(_footnoteFormat, location.PartIndex),
            DocxPart.Endnote => Format(_endnoteFormat, location.PartIndex),
            DocxPart.Comment => Format(_commentFormat, number),
            DocxPart.Glossary => Strings.Report_Location_Glossary_Text,
            DocxPart.Chart => Format(_docxChartFormat, number),
            DocxPart.SmartArt => Format(_docxSmartArtFormat, number),
            DocxPart.CustomXml => Format(_customXmlFormat, number),
            _ => Strings.Report_Location_Unknown_Text,
        };
    }

    // PartIndex is 3 * section + type (0 default, 1 first page, 2 even pages).
    private static string FormatHeaderOrFooter(CompositeFormat format, int partIndex)
    {
        string type = (partIndex % DocxHeaderTypeCount) switch
        {
            0 => Strings.Report_Location_HeaderKind_Default_Text,
            1 => Strings.Report_Location_HeaderKind_First_Text,
            _ => Strings.Report_Location_HeaderKind_Even_Text,
        };
        return string.Format(CultureInfo.CurrentCulture, format, (partIndex / DocxHeaderTypeCount) + 1, type);
    }

    private static string? FormatDocxContent(DocxContent content) => content switch
    {
        DocxContent.Paragraph => null,
        DocxContent.DeletedText => Strings.Report_Location_DeletedText_Text,
        DocxContent.FieldCode => Strings.Report_Location_FieldCode_Text,
        DocxContent.HyperlinkTarget => Strings.Report_Location_HyperlinkTarget_Text,
        DocxContent.HyperlinkTooltip => Strings.Report_Location_HyperlinkTooltip_Text,
        DocxContent.AltDescription => Strings.Report_Location_AltDescription_Text,
        DocxContent.AltTitle => Strings.Report_Location_AltTitle_Text,
        _ => null,
    };

    private static string Format(CompositeFormat format, int number) => string.Format(CultureInfo.CurrentCulture, format, number);

    private static string Join(params string?[] parts)
    {
        var builder = new StringBuilder();
        foreach (string? part in parts)
        {
            if (string.IsNullOrEmpty(part))
            {
                continue;
            }

            if (builder.Length > 0)
            {
                builder.Append(Strings.Report_Location_Separator_Text);
            }

            builder.Append(part);
        }

        return builder.ToString();
    }
}
