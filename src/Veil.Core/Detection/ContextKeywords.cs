using System.Buffers;

namespace Veil.Core.Detection;

/// <summary>
/// A set of context keywords (for example "sđt" for phone numbers) used to raise a finding's confidence.
/// Matching ignores case and diacritics and only accepts whole words.
/// </summary>
internal sealed class ContextKeywords
{
    // Characters before the match that are searched for a keyword. Wider windows start catching unrelated words.
    private const int WindowLength = 30;

    private const int StackLimit = 256;

    private readonly string[] _foldedKeywords;
    private readonly SearchValues<string> _anyKeyword;

    private ContextKeywords(string[] keywords)
    {
        // Keywords are written with diacritics for readability and folded once here.
        _foldedKeywords = new string[keywords.Length];
        for (int i = 0; i < keywords.Length; i++)
        {
            _foldedKeywords[i] = TextNormalizer.Fold(keywords[i]);
        }

        _anyKeyword = SearchValues.Create(_foldedKeywords, StringComparison.Ordinal);
    }

    /// <summary>Keywords that suggest a phone number.</summary>
    public static ContextKeywords Phone { get; } = new(
    [
        "sđt", "sdt", "đt", "điện thoại", "di động", "dđ", "mobile", "phone", "tel", "hotline", "zalo", "liên hệ",
    ]);

    /// <summary>Keywords that suggest a 12-digit citizen identity number.</summary>
    public static ContextKeywords CitizenId { get; } = new(
    [
        "cccd", "căn cước", "số định danh", "định danh cá nhân",
    ]);

    /// <summary>Keywords that suggest a 9-digit legacy identity number.</summary>
    public static ContextKeywords LegacyId { get; } = new(
    [
        "cmnd", "chứng minh", "cmt", "số cm",
    ]);

    /// <summary>Keywords that suggest a payment card number.</summary>
    public static ContextKeywords PaymentCard { get; } = new(
    [
        "số thẻ", "thẻ", "card", "visa", "mastercard", "atm", "napas",
    ]);

    /// <summary>Keywords (and common bank names) that suggest a bank account number.</summary>
    public static ContextKeywords BankAccount { get; } = new(
    [
        "stk", "số tài khoản", "tài khoản", "tk", "account", "a/c", "số tk",
        "vietcombank", "vcb", "techcombank", "tcb", "bidv", "vietinbank", "agribank", "mbbank", "mb bank", "acb", "tpbank",
        "vpbank", "sacombank", "hdbank", "vib", "shb", "ocb", "msb", "seabank", "eximbank", "lpbank", "shinhan",
    ]);

    /// <summary>Keywords that suggest a tax code.</summary>
    public static ContextKeywords TaxCode { get; } = new(
    [
        "mst", "mã số thuế", "mã số doanh nghiệp", "tax code",
    ]);

    /// <summary>Keywords that suggest a passport number.</summary>
    public static ContextKeywords Passport { get; } = new(
    [
        "hộ chiếu", "passport", "số hc",
    ]);

    /// <summary>Keywords that suggest a social insurance number.</summary>
    public static ContextKeywords SocialInsurance { get; } = new(
    [
        "bhxh", "bảo hiểm xã hội", "sổ bhxh", "mã số bhxh",
    ]);

    /// <summary>Keywords that suggest a health insurance number.</summary>
    public static ContextKeywords HealthInsurance { get; } = new(
    [
        "bhyt", "bảo hiểm y tế", "thẻ bhyt",
    ]);

    /// <summary>Keywords that suggest a driver license number.</summary>
    public static ContextKeywords DriverLicense { get; } = new(
    [
        "gplx", "giấy phép lái xe", "bằng lái", "driver license", "driver licence", "driving licence",
    ]);

    /// <summary>Keywords that suggest a date of birth.</summary>
    public static ContextKeywords DateOfBirth { get; } = new(
    [
        "ngày sinh", "sinh ngày", "ngày tháng năm sinh", "ns", "dob", "date of birth", "birthday",
    ]);

    /// <summary>Keywords that suggest a birth year written alone (accepted only for a bare year).</summary>
    public static ContextKeywords BirthYear { get; } = new(
    [
        "năm sinh",
    ]);

    /// <summary>Keywords that suggest a vehicle license plate.</summary>
    public static ContextKeywords LicensePlate { get; } = new(
    [
        "biển số", "bks", "bsx", "biển kiểm soát",
    ]);

    /// <summary>Keywords that suggest an IP address.</summary>
    public static ContextKeywords IpAddress { get; } = new(
    [
        "ip", "địa chỉ ip", "server", "host", "máy chủ", "gateway",
    ]);

    /// <summary>Keywords that suggest a MAC address.</summary>
    public static ContextKeywords MacAddress { get; } = new(
    [
        "mac",
    ]);

    /// <summary>Checks the text just before a match and the segment context for a keyword.</summary>
    /// <param name="segment">The segment that contains the match.</param>
    /// <param name="matchStart">Start offset of the match in <see cref="Model.TextSegment.Text"/>.</param>
    /// <returns><see langword="true"/> when a keyword is found.</returns>
    public bool IsNear(Model.TextSegment segment, int matchStart) => Match(segment, matchStart) != Model.FindingEvidence.None;

    /// <summary>Checks the text just before a match and the segment context for a keyword and tells where it was found.</summary>
    /// <param name="segment">The segment that contains the match.</param>
    /// <param name="matchStart">Start offset of the match in <see cref="Model.TextSegment.Text"/>.</param>
    /// <returns>
    /// <see cref="Model.FindingEvidence.ContextKeyword"/> when the keyword stands in the text before the match (this is
    /// checked first), <see cref="Model.FindingEvidence.ColumnHeader"/> when it stands in the segment context, otherwise
    /// <see cref="Model.FindingEvidence.None"/>.
    /// </returns>
    public Model.FindingEvidence Match(Model.TextSegment segment, int matchStart)
    {
        int end = Math.Clamp(matchStart, 0, segment.Text.Length);
        int start = Math.Max(0, end - WindowLength);
        if (end > start && ContainsKeyword(segment.Text.AsSpan(start, end - start)))
        {
            return Model.FindingEvidence.ContextKeyword;
        }

        return !string.IsNullOrEmpty(segment.Context) && ContainsKeyword(segment.Context)
            ? Model.FindingEvidence.ColumnHeader
            : Model.FindingEvidence.None;
    }

    /// <summary>Checks a text (for example a column header) for a keyword.</summary>
    /// <param name="text">The text to search.</param>
    /// <returns><see langword="true"/> when the text contains a keyword as a whole word.</returns>
    public bool IsMatch(string text) => ContainsKeyword(text);

    // Folds the text (without allocating when it is short and made of ordinary letters) and looks for a whole-word keyword.
    private bool ContainsKeyword(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return false;
        }

        if (text.Length <= StackLimit)
        {
            Span<char> buffer = stackalloc char[text.Length];
            if (TextNormalizer.TryFold(text, buffer, out int length))
            {
                return ContainsFoldedKeyword(buffer[..length]);
            }
        }

        return ContainsFoldedKeyword(TextNormalizer.Fold(text));
    }

    private bool ContainsFoldedKeyword(ReadOnlySpan<char> foldedText)
    {
        // Most text has no keyword at all: one pass tells.
        if (foldedText.IndexOfAny(_anyKeyword) < 0)
        {
            return false;
        }

        foreach (string keyword in _foldedKeywords)
        {
            int from = 0;
            while (from < foldedText.Length)
            {
                int index = foldedText[from..].IndexOf(keyword, StringComparison.Ordinal);
                if (index < 0)
                {
                    break;
                }

                index += from;
                int after = index + keyword.Length;
                bool startsWord = index == 0 || !char.IsLetterOrDigit(foldedText[index - 1]);
                bool endsWord = after >= foldedText.Length || !char.IsLetterOrDigit(foldedText[after]);
                if (startsWord && endsWord)
                {
                    return true;
                }

                from = index + 1;
            }
        }

        return false;
    }
}
