using Veil.Core.Documents.Xlsx;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

public sealed class HeaderFooterTextTests
{
    // An edit of the first occurrence of 'find' in the text of a section.
    private static ResolvedEdit[] Edit(string sectionText, string find, string replacement)
    {
        int start = sectionText.IndexOf(find, StringComparison.Ordinal);
        Assert.True(start >= 0, "The text to edit is not in the section.");
        return [new ResolvedEdit(start, start + find.Length, replacement)];
    }

    private static string Apply(string raw, int section, string find, string replacement)
    {
        var edits = new ResolvedEdit[]?[HeaderFooterText.SectionCount];
        edits[section] = Edit(HeaderFooterText.GetSectionTexts(raw)[section], find, replacement);
        return HeaderFooterText.ApplyEdits(raw, edits);
    }

    [Theory]
    [InlineData("&LLeft&CCenter&RRight", "Left", "Center", "Right")]
    [InlineData("Plain", "", "Plain", "")]
    [InlineData("", "", "", "")]
    [InlineData("&Lcskh@example.com", "cskh@example.com", "", "")]
    [InlineData("&R&Bcskh@&Bexample.com", "", "", "cskh@example.com")]
    [InlineData("Before&LLeft", "Left", "Before", "")]
    [InlineData("&LA&CB&LC", "AC", "B", "")]
    [InlineData("&RA&LB&CC&RD", "B", "C", "AD")]
    public void GetSectionTexts_Sections_SplitsLeftCenterRight(string raw, string left, string center, string right)
    {
        Assert.Equal([left, center, right], HeaderFooterText.GetSectionTexts(raw));
    }

    [Fact]
    public void GetSectionTexts_Null_ReturnsThreeEmptySections()
    {
        Assert.Equal(["", "", ""], HeaderFooterText.GetSectionTexts(null));
    }

    [Theory]
    [InlineData("&BBold&B&IItalic&I&UUnder&U", "BoldItalicUnder")]
    [InlineData("&E&S&X&Y&O&HText", "Text")]
    [InlineData("&\"Arial,Bold\"Text", "Text")]
    [InlineData("&\"-,Regular\"&CText", "Text")]
    [InlineData("&12Text", "Text")]
    [InlineData("&9Text", "Text")]
    [InlineData("&K0000FFText", "Text")]
    [InlineData("&Kff00aaText", "Text")]
    [InlineData("&K01+000Text", "Text")]
    [InlineData("&K04-025Text", "Text")]
    [InlineData("&K0000FF123", "123")]
    [InlineData("&K01+000123", "123")]
    [InlineData("&\"Arial,Bold\"&14&K0000FF&BText&B", "Text")]
    public void GetSectionTexts_FormatFontSizeAndColourCodes_AreNotText(string raw, string expected)
    {
        Assert.Equal(expected, HeaderFooterText.GetSectionTexts(raw)[1]);
    }

    [Theory]
    [InlineData("&1234", "4")]
    [InlineData("&123456", "456")]
    [InlineData("&12 345", " 345")]
    [InlineData("&1", "")]
    public void GetSectionTexts_Size_ReadsAtMostThreeDigits(string raw, string expected)
    {
        Assert.Equal(expected, HeaderFooterText.GetSectionTexts(raw)[1]);
    }

    [Theory]
    [InlineData("Page &P", "Page  ")]
    [InlineData("&P of &N", "  of  ")]
    [InlineData("&D&T&F&A&Z&G", "      ")]
    [InlineData("0912&P345", "0912 345")]
    public void GetSectionTexts_Fields_AreOneSpace(string raw, string expected)
    {
        Assert.Equal(expected, HeaderFooterText.GetSectionTexts(raw)[1]);
    }

    [Theory]
    [InlineData("Tom && Jerry", "Tom & Jerry")]
    [InlineData("&&", "&")]
    [InlineData("&&12", "&12")]
    [InlineData("&&&&", "&&")]
    [InlineData("&&L", "&L")]
    public void GetSectionTexts_DoubleAmpersand_IsOneAmpersand(string raw, string expected)
    {
        Assert.Equal(expected, HeaderFooterText.GetSectionTexts(raw)[1]);
    }

    [Theory]
    [InlineData("&Qx", "&Qx")]
    [InlineData("abc&", "abc&")]
    [InlineData("&", "&")]
    [InlineData("&K12", "&K12")]
    [InlineData("&KGGGGGGx", "&KGGGGGGx")]
    [InlineData("&K01*000", "&K01*000")]
    [InlineData("&\"unterminated", "&\"unterminated")]
    [InlineData("&lleft", "&lleft")]
    [InlineData("a&-b", "a&-b")]
    public void GetSectionTexts_UnknownCodeOrTrailingAmpersand_IsText(string raw, string expected)
    {
        Assert.Equal(expected, HeaderFooterText.GetSectionTexts(raw)[1]);
    }

    [Fact]
    public void GetSectionTexts_ValueSplitByAFormatCode_StaysInOnePiece()
    {
        Assert.Equal("cskh@example.com", HeaderFooterText.GetSectionTexts("&Lcskh@&Bexample.com")[0]);
    }

    [Theory]
    [InlineData("&LLeft&CCenter&RRight")]
    [InlineData("Plain")]
    [InlineData("&Lcskh@&Bexample.com&R&\"Arial,Bold\"&12&K01+000Page &P of &N")]
    [InlineData("Tom && Jerry &&")]
    [InlineData("&Qx abc& &K12 &\"open")]
    [InlineData("&LA&CB&LC")]
    [InlineData("")]
    public void ApplyEdits_NoEdits_ReturnsTheSameString(string raw)
    {
        Assert.Same(raw, HeaderFooterText.ApplyEdits(raw, new ResolvedEdit[]?[HeaderFooterText.SectionCount]));
        Assert.Same(raw, HeaderFooterText.ApplyEdits(raw, [[], [], []]));
    }

    [Fact]
    public void ApplyEdits_EditWithTheSameText_ReturnsTheSameString()
    {
        string raw = "&LHello&RWorld &P";

        Assert.Same(raw, Apply(raw, 0, "Hello", "Hello"));
    }

    [Fact]
    public void ApplyEdits_ReplacementInASection_KeepsTheCodesAndTheOtherSections()
    {
        Assert.Equal("&L&BCall [P]&B&CPage &P", Apply("&L&BCall 0912345678&B&CPage &P", 0, "0912345678", "[P]"));
    }

    [Fact]
    public void ApplyEdits_ValueSplitByAFormatCode_PutsTheReplacementInTheFirstPiece()
    {
        string raw = "&LHotline 0912 345 678&R&Bcskh@&Bexample.com";
        var edits = new ResolvedEdit[]?[]
        {
            Edit("Hotline 0912 345 678", "0912 345 678", "[PHONE]"),
            null,
            Edit("cskh@example.com", "cskh@example.com", "[EMAIL]"),
        };

        Assert.Equal("&LHotline [PHONE]&R&B[EMAIL]&B", HeaderFooterText.ApplyEdits(raw, edits));
    }

    [Fact]
    public void ApplyEdits_ValueAcrossAField_KeepsTheFieldCode()
    {
        // The field counts as one space in the scanned text; its code stays and the later text is cut.
        Assert.Equal("&Lcall [P]&P", Apply("&Lcall 0912&P345678", 0, "0912 345678", "[P]"));
    }

    [Fact]
    public void ApplyEdits_FieldOutsideTheEdit_IsKept()
    {
        Assert.Equal("Page &P: [P]&N", Apply("Page &P: 0912&N", 1, "0912", "[P]"));
    }

    [Fact]
    public void ApplyEdits_AmpersandInTheReplacement_IsEscaped()
    {
        Assert.Equal("&LA && B", Apply("&LA 0912", 0, "0912", "& B"));
    }

    [Fact]
    public void ApplyEdits_AmpersandInTheUntouchedPartOfAPiece_StaysEscaped()
    {
        Assert.Equal("&LA && B [P]", Apply("&LA && B 0912", 0, "0912", "[P]"));
    }

    [Fact]
    public void ApplyEdits_TextBeforeTheFirstSectionCode_IsTheCenter()
    {
        Assert.Equal("Call [P]&RRight", Apply("Call 0912&RRight", 1, "0912", "[P]"));
    }

    [Fact]
    public void ApplyEdits_SectionThatAppearsAgain_IsEditedAsOne()
    {
        Assert.Equal("&LA [X]&CB&L", Apply("&LA 0912&CB&LC 345", 0, "0912C 345", "[X]"));
    }

    [Fact]
    public void ApplyEdits_ReplacementStartingWithADigitAfterASize_GetsASpaceSoTheSizeStaysThree()
    {
        Assert.Equal("&12 007 X", Apply("&12Tom X", 1, "Tom", "007"));
    }

    [Fact]
    public void ApplyEdits_ReplacementStartingWithADigitAfterAColour_NeedsNoSpace()
    {
        Assert.Equal("&K0000FF007 X", Apply("&K0000FFTom X", 1, "Tom", "007"));
    }

    [Fact]
    public void ApplyEdits_Deletion_RemovesTheText()
    {
        Assert.Equal("&LCall &B&BEnd", Apply("&LCall 0912&B&BEnd", 0, "0912", string.Empty));
    }

    [Fact]
    public void ApplyEdits_UnknownCodeInAnEditedPiece_BecomesEscapedText()
    {
        Assert.Equal("&LCall &&Q [P]", Apply("&LCall &Q 0912", 0, "0912", "[P]"));
    }

    [Fact]
    public void ApplyEdits_EditAtTheFieldOnly_DropsTheReplacementButKeepsTheCode()
    {
        string raw = "&LA&PB";

        // The replacement of a field piece is discarded: the code is always kept.
        Assert.Equal("&LA&PB", Apply(raw, 0, " ", "X"));
    }

    [Fact]
    public void ApplyEdits_Arguments_AreChecked()
    {
        Assert.Throws<ArgumentNullException>(() => HeaderFooterText.ApplyEdits(null!, []));
        Assert.Throws<ArgumentNullException>(() => HeaderFooterText.ApplyEdits("x", null!));
    }

    [Fact]
    public void ApplyEdits_EditsOfOneSectionOnly_LeaveTheOthersByteForByte()
    {
        string raw = "&L&\"Arial,Bold\"&12L 0912&C&K01+000C && c&R&D&T";

        string result = Apply(raw, 0, "0912", "[P]");

        Assert.Equal("&L&\"Arial,Bold\"&12L [P]&C&K01+000C && c&R&D&T", result);
    }
}
