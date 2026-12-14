using System.Globalization;
using System.Text;
using Veil.App.Resources;
using Veil.Core.Model;

namespace Veil.App.ViewModels.Review;

/// <summary>
/// Turns the structured <see cref="Location"/> of a finding into the text the review screen shows (the location holds data
/// only, see its documentation). Also gives the short name of the place (a sheet or a part of a document) that the table
/// column "where" lists.
/// </summary>
internal static class LocationFormatter
{
    // Slots of a header/footer location: 3 * slot + section (see XlsxLocation.Index).
    private const int SectionsPerSlot = 3;
    private const int SlotCount = 6;

    // Header and footer parts of a Word document: 3 * section + type (see DocxLocation.PartIndex).
    private const int TypesPerSection = 3;
    private const int FirstPageType = 1;
    private const int EvenPageType = 2;

    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _cellFormat = CompositeFormat.Parse(Strings.Review_Loc_Cell_Format);
    private static readonly CompositeFormat _headerFooterFormat = CompositeFormat.Parse(Strings.Review_Loc_HeaderFooter_Format);
    private static readonly CompositeFormat _paragraphFormat = CompositeFormat.Parse(Strings.Review_Loc_Paragraph_Format);
    private static readonly CompositeFormat _tableFormat = CompositeFormat.Parse(Strings.Review_Loc_Table_Format);
    private static readonly CompositeFormat _joinFormat = CompositeFormat.Parse(Strings.Review_Loc_Join_Format);
    private static readonly CompositeFormat _headerFormat = CompositeFormat.Parse(Strings.Review_Loc_Header_Format);
    private static readonly CompositeFormat _footerFormat = CompositeFormat.Parse(Strings.Review_Loc_Footer_Format);
    private static readonly CompositeFormat _footnoteFormat = CompositeFormat.Parse(Strings.Review_Loc_Footnote_Format);
    private static readonly CompositeFormat _endnoteFormat = CompositeFormat.Parse(Strings.Review_Loc_Endnote_Format);
    private static readonly CompositeFormat _commentFormat = CompositeFormat.Parse(Strings.Review_Loc_Comment_Format);
    private static readonly CompositeFormat _chartFormat = CompositeFormat.Parse(Strings.Review_Loc_Chart_Format);
    private static readonly CompositeFormat _smartArtFormat = CompositeFormat.Parse(Strings.Review_Loc_SmartArt_Format);
    private static readonly CompositeFormat _customXmlFormat = CompositeFormat.Parse(Strings.Review_Loc_CustomXml_Format);
    private static readonly CompositeFormat _lineFormat = CompositeFormat.Parse(Strings.Review_Loc_Line_Format);

    /// <summary>Gets the full text of a location, for example <c>Sheet1!D15 · công thức</c> or <c>Thân văn bản · đoạn 12</c>.</summary>
    /// <param name="location">The location of the finding.</param>
    /// <returns>The text; never empty.</returns>
    public static string Format(Location location)
    {
        ArgumentNullException.ThrowIfNull(location);

        return location switch
        {
            XlsxLocation xlsx => FormatXlsx(xlsx),
            DocxLocation docx => FormatDocx(docx),
            TextLocation text => string.Format(CultureInfo.CurrentCulture, _lineFormat, text.SegmentIndex + 1),
            _ => Strings.Review_Place_Text,
        };
    }

    /// <summary>Gets the short name of the place of a location: the sheet of a workbook, the part of a document.</summary>
    /// <param name="location">The location of the finding.</param>
    /// <returns>The sheet name, or the kind of the part (a header or footer also names its section); never empty.</returns>
    public static string Place(Location location)
    {
        ArgumentNullException.ThrowIfNull(location);

        return location switch
        {
            XlsxLocation xlsx => xlsx.SheetName,
            DocxLocation docx => docx.Part switch
            {
                DocxPart.Body => Strings.Review_Loc_Body_Text,
                DocxPart.Header or DocxPart.Footer => StoryName(docx),
                DocxPart.Footnote => Strings.Review_Place_Footnote_Text,
                DocxPart.Endnote => Strings.Review_Place_Endnote_Text,
                DocxPart.Comment => Strings.Review_Place_Comment_Text,
                DocxPart.Glossary => Strings.Review_Loc_Glossary_Text,
                DocxPart.Chart => Strings.Review_Place_Chart_Text,
                DocxPart.SmartArt => Strings.Review_Place_SmartArt_Text,
                _ => Strings.Review_Place_CustomXml_Text,
            },
            _ => Strings.Review_Place_Text,
        };
    }

    private static string FormatXlsx(XlsxLocation location)
    {
        string where = location.CellReference is { Length: > 0 } reference
            ? string.Format(CultureInfo.CurrentCulture, _cellFormat, location.SheetName, reference)
            : location.SheetName;

        return location.Part switch
        {
            XlsxPart.Cell => where,
            XlsxPart.Formula => where + Strings.Review_Loc_Suffix_Formula,
            XlsxPart.Note => where + Strings.Review_Loc_Suffix_Note,
            XlsxPart.ThreadedComment => where + Strings.Review_Loc_Suffix_ThreadedComment,
            XlsxPart.HeaderFooter => FormatHeaderFooter(location),
            XlsxPart.Drawing => where + Strings.Review_Loc_Suffix_Drawing,
            XlsxPart.Chart => where + Strings.Review_Loc_Suffix_Chart,
            XlsxPart.DataValidation => where + Strings.Review_Loc_Suffix_DataValidation,
            XlsxPart.Hyperlink => where + (location.Index % 3) switch
            {
                0 => Strings.Review_Loc_Suffix_HyperlinkTarget,
                1 => Strings.Review_Loc_Suffix_HyperlinkTooltip,
                _ => Strings.Review_Loc_Suffix_HyperlinkText,
            },
            XlsxPart.AltText => where + (location.Index % 2 == 0 ? Strings.Review_Loc_Suffix_AltDescription : Strings.Review_Loc_Suffix_AltTitle),
            _ => where + Strings.Review_Loc_Suffix_SmartArt,
        };
    }

    private static string FormatHeaderFooter(XlsxLocation location)
    {
        int slot = Math.Clamp(location.Index / SectionsPerSlot, 0, SlotCount - 1);
        int section = location.Index % SectionsPerSlot;
        string slotName = slot switch
        {
            0 => Strings.Review_Loc_Slot_OddHeader,
            1 => Strings.Review_Loc_Slot_OddFooter,
            2 => Strings.Review_Loc_Slot_EvenHeader,
            3 => Strings.Review_Loc_Slot_EvenFooter,
            4 => Strings.Review_Loc_Slot_FirstHeader,
            _ => Strings.Review_Loc_Slot_FirstFooter,
        };
        string sectionName = section switch
        {
            0 => Strings.Review_Loc_Section_Left,
            1 => Strings.Review_Loc_Section_Center,
            _ => Strings.Review_Loc_Section_Right,
        };

        return string.Format(CultureInfo.CurrentCulture, _headerFooterFormat, location.SheetName, slotName, sectionName);
    }

    private static string FormatDocx(DocxLocation location)
    {
        string story = StoryName(location);
        // The text nodes of a custom XML part are not paragraphs, so they are not numbered like them.
        bool hasParagraph = location.Part != DocxPart.CustomXml;
        string where;
        if (location.Cell is { } cell)
        {
            string table = string.Format(CultureInfo.CurrentCulture, _tableFormat, cell.Table + 1, cell.Row + 1, cell.Column + 1);
            where = location.Part == DocxPart.Body ? table : string.Format(CultureInfo.CurrentCulture, _joinFormat, story, table);
        }
        else if (hasParagraph)
        {
            where = string.Format(CultureInfo.CurrentCulture, _paragraphFormat, story, location.Paragraph + 1);
        }
        else
        {
            where = story;
        }

        if (location.InTextBox)
        {
            where += Strings.Review_Loc_Suffix_TextBox;
        }

        return location.Content switch
        {
            DocxContent.Paragraph => where,
            DocxContent.DeletedText => where + Strings.Review_Loc_Suffix_Deleted,
            DocxContent.FieldCode => where + Strings.Review_Loc_Suffix_FieldCode,
            DocxContent.HyperlinkTarget => where + Strings.Review_Loc_Suffix_HyperlinkTarget,
            DocxContent.HyperlinkTooltip => where + Strings.Review_Loc_Suffix_HyperlinkTooltip,
            DocxContent.AltDescription => where + Strings.Review_Loc_Suffix_AltDescription,
            _ => where + Strings.Review_Loc_Suffix_AltTitle,
        };
    }

    // The name of the story the paragraph is in: "Thân văn bản", "Header mục 1 (trang đầu)", "Comment 3"...
    private static string StoryName(DocxLocation location)
    {
        switch (location.Part)
        {
            case DocxPart.Body:
                return Strings.Review_Loc_Body_Text;
            case DocxPart.Header:
            case DocxPart.Footer:
                int section = (location.PartIndex / TypesPerSection) + 1;
                string name = string.Format(
                    CultureInfo.CurrentCulture,
                    location.Part == DocxPart.Header ? _headerFormat : _footerFormat,
                    section);
                return (location.PartIndex % TypesPerSection) switch
                {
                    FirstPageType => name + Strings.Review_Loc_Suffix_FirstPage,
                    EvenPageType => name + Strings.Review_Loc_Suffix_EvenPage,
                    _ => name,
                };
            case DocxPart.Footnote:
                return string.Format(CultureInfo.CurrentCulture, _footnoteFormat, location.PartIndex);
            case DocxPart.Endnote:
                return string.Format(CultureInfo.CurrentCulture, _endnoteFormat, location.PartIndex);
            case DocxPart.Comment:
                return string.Format(CultureInfo.CurrentCulture, _commentFormat, location.PartIndex + 1);
            case DocxPart.Glossary:
                return Strings.Review_Loc_Glossary_Text;
            case DocxPart.Chart:
                return string.Format(CultureInfo.CurrentCulture, _chartFormat, location.PartIndex + 1);
            case DocxPart.SmartArt:
                return string.Format(CultureInfo.CurrentCulture, _smartArtFormat, location.PartIndex + 1);
            default:
                return string.Format(CultureInfo.CurrentCulture, _customXmlFormat, location.PartIndex + 1);
        }
    }
}

