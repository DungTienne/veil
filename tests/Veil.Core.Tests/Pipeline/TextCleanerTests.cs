using Veil.Core.Detection;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Restoration;
using Veil.Core.Tests.Detection;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

public sealed class TextCleanerTests
{
    private static TextCleaner CreateCleaner(Profile? profile = null, int seed = 1) =>
        new(profile ?? PipelineTestData.MockupProfile(), new Random(seed));

    private static Profile FakeProfile() => PipelineTestData.OnlyRules(
        PipelineTestData.BuiltIn("builtin.phone", FindingKind.Phone, RedactionMethod.Fake),
        PipelineTestData.BuiltIn("builtin.email", FindingKind.Email, RedactionMethod.Fake));

    [Fact]
    public void Clean_MockupText_GivesTheExpectedText()
    {
        TextCleanResult result = CreateCleaner().Run(PipelineTestData.MockupText);

        Assert.Equal(PipelineTestData.MockupCleanedText, result.CleanedText);
    }

    [Fact]
    public void Clean_MockupText_ReportsCountsAndTheAllowedHotline()
    {
        TextCleanResult result = CreateCleaner().Run(PipelineTestData.MockupText);

        Assert.Equal(2, result.CountsByKind[FindingKind.Phone]);
        Assert.Equal(2, result.CountsByKind[FindingKind.Email]);
        Assert.Equal(1, result.CountsByKind[FindingKind.CitizenId]);
        Assert.False(result.CountsByKind.ContainsKey(FindingKind.Custom));
        Assert.Equal(1, result.AllowedCount);
        Assert.Equal("1900 6868", Assert.Single(result.Allowed).Value);
        Assert.Empty(result.InvalidRules);
        Assert.Empty(result.TimedOutRuleIds);
    }

    [Fact]
    public void Clean_MockupText_ReplacementsPointAtTheNewValuesInTheCleanedText()
    {
        TextCleanResult result = CreateCleaner().Run(PipelineTestData.MockupText);

        string[] expected = ["[SĐT_001]", "[EMAIL_001]", "************", "[SĐT_002]", "[EMAIL_002]"];
        Assert.Equal(expected, result.Replacements.Select(span => result.CleanedText.Substring(span.Start, span.Length)));
        Assert.Equal(
            [FindingKind.Phone, FindingKind.Email, FindingKind.CitizenId, FindingKind.Phone, FindingKind.Email],
            result.Replacements.Select(span => span.Kind));
        Assert.Equal(
            ["builtin.phone", "builtin.email", "builtin.citizen-id", "builtin.phone", "builtin.email"],
            result.Replacements.Select(span => span.RuleId));
        Assert.All(result.Replacements, span => Assert.Equal(Confidence.High, span.Confidence));
    }

    [Fact]
    public void Clean_WithoutAllowlist_AlsoRedactsTheMediumConfidenceHotline()
    {
        var cleaner = CreateCleaner(PipelineTestData.Default());

        TextCleanResult result = cleaner.Run("số tổng đài 1900 6868 nhé");

        Assert.Equal("số tổng đài [SĐT_001] nhé", result.CleanedText);
        Assert.Equal(Confidence.Medium, Assert.Single(result.Replacements).Confidence);
    }

    [Fact]
    public void Clean_SamePhoneInDifferentFormats_GetsOnePseudonym()
    {
        TextCleanResult result = CreateCleaner().Run("0912 345 678 / +84912345678 / 0987654321");

        Assert.Equal("[SĐT_001] / [SĐT_001] / [SĐT_002]", result.CleanedText);
    }

    [Fact]
    public void Clean_CalledTwice_KeepsPseudonymsConsistentAcrossCalls()
    {
        var cleaner = CreateCleaner();

        TextCleanResult first = cleaner.Run("A: 0912 345 678");
        TextCleanResult second = cleaner.Run("B: 0987 654 321, lại A: 0912345678");

        Assert.Equal("A: [SĐT_001]", first.CleanedText);
        Assert.Equal("B: [SĐT_002], lại A: [SĐT_001]", second.CleanedText);
    }

    [Fact]
    public void Reset_AfterCleaning_NumbersPseudonymsAgainFromOne()
    {
        var cleaner = CreateCleaner();
        cleaner.Run("0912 345 678");
        cleaner.Run("0987 654 321");

        cleaner.Reset();
        TextCleanResult result = cleaner.Run("0987 654 321");

        Assert.Equal("[SĐT_001]", result.CleanedText);
    }

    [Fact]
    public void Clean_ItsOwnOutput_DoesNotRedactAgain()
    {
        var cleaner = CreateCleaner();
        string once = cleaner.Run(PipelineTestData.MockupText).CleanedText;

        TextCleanResult twice = cleaner.Run(once);

        Assert.Equal(once, twice.CleanedText);
        Assert.Empty(twice.Replacements);
        Assert.Empty(twice.CountsByKind);
    }

    [Fact]
    public void Clean_FakeValuesPastedBack_AreNotRedactedAgain()
    {
        var cleaner = CreateCleaner(FakeProfile());
        TextCleanResult first = cleaner.Run("gọi 0912 345 678 hoặc mail a.b@gmail.com");
        Assert.Equal(2, first.Replacements.Count);
        Assert.NotEqual("gọi 0912 345 678 hoặc mail a.b@gmail.com", first.CleanedText);

        TextCleanResult second = cleaner.Run(first.CleanedText);

        Assert.Equal(first.CleanedText, second.CleanedText);
        Assert.Empty(second.Replacements);
    }

    [Fact]
    public void Clean_FakeValuesAfterReset_AreFoundAgain()
    {
        var cleaner = CreateCleaner(FakeProfile());
        string cleaned = cleaner.Run("gọi 0912 345 678").CleanedText;

        cleaner.Reset();

        Assert.Single(cleaner.Run(cleaned).Replacements);
    }

    [Fact]
    public void Clean_FakeValuesWithTheSameSeed_AreRepeatable()
    {
        const string Text = "gọi 0912 345 678 hoặc mail a.b@gmail.com";

        string first = CreateCleaner(FakeProfile(), seed: 7).Run(Text).CleanedText;
        string second = CreateCleaner(FakeProfile(), seed: 7).Run(Text).CleanedText;

        Assert.Equal(first, second);
        Assert.DoesNotContain("0912 345 678", first);
        Assert.DoesNotContain("a.b@gmail.com", first);
    }

    [Fact]
    public void Clean_ReplacementsOfDifferentLength_AreLocatedInTheCleanedText()
    {
        var profile = PipelineTestData.OnlyRules(
            PipelineTestData.BuiltIn("builtin.phone", FindingKind.Phone, RedactionMethod.Remove),
            PipelineTestData.BuiltIn("builtin.email", FindingKind.Email, RedactionMethod.Label, "E"));
        var cleaner = CreateCleaner(profile);

        TextCleanResult result = cleaner.Run("a 0912345678 b\r\nmail x@y.vn!\rend");

        Assert.Equal("a  b\r\nmail [E]!\rend", result.CleanedText);
        Assert.Collection(
            result.Replacements,
            removed => Assert.Equal((2, 0), (removed.Start, removed.Length)),
            label => Assert.Equal("[E]", result.CleanedText.Substring(label.Start, label.Length)));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void Clean_AnyLineBreak_IsKept(string lineBreak)
    {
        string text = string.Join(lineBreak, "a 0912 345 678", string.Empty, "b");

        TextCleanResult result = CreateCleaner().Run(text);

        Assert.Equal(string.Join(lineBreak, "a [SĐT_001]", string.Empty, "b"), result.CleanedText);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n\n")]
    [InlineData("không có gì cần che")]
    public void Clean_TextWithNothingToFind_ReturnsItUnchanged(string text)
    {
        TextCleanResult result = CreateCleaner().Run(text);

        Assert.Equal(text, result.CleanedText);
        Assert.Empty(result.Replacements);
        Assert.Empty(result.CountsByKind);
        Assert.Equal(0, result.AllowedCount);
    }

    [Fact]
    public void Clean_CustomRuleOnTopOfBuiltIn_UsesItsOwnPseudonymLabel()
    {
        var customer = PipelineTestData.Keywords("custom.customer", RedactionMethod.Pseudonym, "KHACH_HANG", "Công ty TNHH Minh Phát");
        var cleaner = CreateCleaner(PipelineTestData.WithRules([customer], new AllowlistEntry("1900 6868")));

        TextCleanResult result = cleaner.Run(PipelineTestData.MockupText);

        Assert.Equal(
            PipelineTestData.MockupCleanedText.Replace("Công ty TNHH Minh Phát", "[KHACH_HANG_001]", StringComparison.Ordinal),
            result.CleanedText);
        Assert.Equal(1, result.CountsByKind[FindingKind.Custom]);
    }

    [Fact]
    public void Clean_LabelCoveringPhoneAndEmail_ReplacesTheWholeSpanOnce()
    {
        var label = new LabelRule("custom.label", "Label", true, new RedactionOptions(RedactionMethod.Label, "LIEN_HE"), ["Liên hệ"], LabelValueEnd.EndOfLine);
        var cleaner = CreateCleaner(PipelineTestData.WithRules([label]));

        TextCleanResult result = cleaner.Run("Liên hệ: 0912 345 678, a.b@gmail.com");

        Assert.Equal("Liên hệ: [LIEN_HE]", result.CleanedText);
        Assert.Equal(1, result.CountsByKind[FindingKind.Custom]);
        Assert.False(result.CountsByKind.ContainsKey(FindingKind.Phone));
    }

    [Fact]
    public void Clean_InvalidRule_IsReportedWithoutBlockingTheOthers()
    {
        var profile = PipelineTestData.WithRules([DetectionTestData.Pattern("(broken", isRegex: true, id: "bad")]);

        TextCleanResult result = CreateCleaner(profile).Run("0912 345 678");

        Assert.Equal("[SĐT_001]", result.CleanedText);
        Assert.Equal(new InvalidRule("bad", CustomRuleError.InvalidRegex), Assert.Single(result.InvalidRules));
    }

    [Fact]
    public void Clean_RegexThatTimesOut_IsReportedOnlyForTheCallWhereItHappened()
    {
        Profile profile = PipelineTestData.WithRules([DetectionTestData.Pattern("(a+)+$", isRegex: true, id: "slow")]);
        var cleaner = new TextCleaner(profile, new Random(1));

        TextCleanResult slow = cleaner.Run(new string('a', 60) + "!");
        TextCleanResult fine = cleaner.Run("ok");

        Assert.Equal(["slow"], slow.TimedOutRuleIds);
        Assert.Empty(fine.TimedOutRuleIds);
    }

    [Fact]
    public void Clean_CancelledToken_ThrowsAndLeavesTheSessionMapUntouched()
    {
        var cleaner = CreateCleaner();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => cleaner.Clean("0987 654 321\n0912 345 678", cts.Token));

        Assert.Equal("[SĐT_001]", cleaner.Run("0912 345 678").CleanedText);
    }

    [Fact]
    public void UpdateProfile_NewProfile_AppliesItAndKeepsThePseudonyms()
    {
        var cleaner = CreateCleaner(PipelineTestData.Default());
        cleaner.Run("0912 345 678");

        cleaner.UpdateProfile(PipelineTestData.Default(new AllowlistEntry("0912 345 678")));
        TextCleanResult allowed = cleaner.Run("0912 345 678 và 0987 654 321");

        Assert.Equal("0912 345 678 và [SĐT_002]", allowed.CleanedText);
        Assert.Equal(1, allowed.AllowedCount);

        cleaner.UpdateProfile(PipelineTestData.Default());
        Assert.Equal("[SĐT_001]", cleaner.Run("0912 345 678").CleanedText);
    }

    // ---- force pseudonyms (plan 24, decision 10) ----

    private static Profile EveryMethodProfile() => PipelineTestData.OnlyRules(
        PipelineTestData.BuiltIn("builtin.phone", FindingKind.Phone, RedactionMethod.MaskAll),
        PipelineTestData.BuiltIn("builtin.email", FindingKind.Email, RedactionMethod.Fake),
        PipelineTestData.BuiltIn("builtin.citizen-id", FindingKind.CitizenId, RedactionMethod.Remove, "CĂN_CƯỚC"));

    [Fact]
    public void Clean_ForcePseudonymsOff_FollowsTheRules()
    {
        var cleaner = new TextCleaner(EveryMethodProfile(), new Random(3));

        TextCleanResult result = cleaner.Run("ĐT 0912 345 678, CCCD 001095012345");

        Assert.False(cleaner.ForcePseudonyms);
        Assert.Equal("ĐT **** *** ***, CCCD ", result.CleanedText);
    }

    [Fact]
    public void Clean_ForcePseudonymsOn_EveryMethodBecomesAPseudonymWithTheLabelOfTheRuleOrTheKind()
    {
        var cleaner = new TextCleaner(EveryMethodProfile(), new Random(3), forcePseudonyms: true);

        TextCleanResult result = cleaner.Run("ĐT 0912 345 678, mail nguyen.van.a@example.com, CCCD 001095012345");

        Assert.Equal("ĐT [SĐT_001], mail [EMAIL_001], CCCD [CĂN_CƯỚC_001]", result.CleanedText);
        Assert.Equal(
            ["[SĐT_001]", "[EMAIL_001]", "[CĂN_CƯỚC_001]"],
            result.Replacements.Select(span => result.CleanedText.Substring(span.Start, span.Length)));
    }

    [Fact]
    public void Clean_ForcePseudonymsOn_ARepeatedValueKeepsItsNumberAndTheSnapshotRestoresIt()
    {
        var cleaner = new TextCleaner(EveryMethodProfile(), forcePseudonyms: true);

        TextCleanResult result = cleaner.Run("0912 345 678 rồi 0987 654 321 rồi 0912.345.678");

        Assert.Equal("[SĐT_001] rồi [SĐT_002] rồi [SĐT_001]", result.CleanedText);
        PseudonymLookup lookup = cleaner.CreatePseudonymLookup();
        Assert.True(lookup.TryGetEntry("[SĐT_001]", out RecoveryEntry? first));
        Assert.Equal("0912 345 678", first.Original);
    }

    [Fact]
    public void Clean_ForcePseudonymsChangedDuringTheSession_AppliesToTheNextCleanAndKeepsTheNumbers()
    {
        var cleaner = new TextCleaner(EveryMethodProfile(), new Random(3));
        Assert.Equal("**** *** ***", cleaner.Run("0912 345 678").CleanedText);

        cleaner.ForcePseudonyms = true;
        Assert.Equal("[SĐT_001]", cleaner.Run("0912 345 678").CleanedText);
        Assert.Equal("[SĐT_002]", cleaner.Run("0987 654 321").CleanedText);

        cleaner.ForcePseudonyms = false;
        Assert.Equal("**** *** ***", cleaner.Run("0912 345 678").CleanedText);

        cleaner.ForcePseudonyms = true;
        Assert.Equal("[SĐT_001]", cleaner.Run("0912 345 678").CleanedText);
    }

    [Fact]
    public void Clean_ForcePseudonymsOn_ResetStartsNumberingAgain()
    {
        var cleaner = new TextCleaner(EveryMethodProfile(), forcePseudonyms: true);
        cleaner.Run("0912 345 678");
        cleaner.Run("0987 654 321");

        cleaner.Reset();

        Assert.True(cleaner.ForcePseudonyms);
        Assert.Equal("[SĐT_001]", cleaner.Run("0987 654 321").CleanedText);
    }

    [Fact]
    public void Clean_ForcePseudonymsOn_UpdateProfileKeepsTheOption()
    {
        var cleaner = new TextCleaner(PipelineTestData.Default(), forcePseudonyms: true);
        cleaner.Run("0912 345 678");

        cleaner.UpdateProfile(EveryMethodProfile());

        Assert.Equal("[SĐT_001] và [SĐT_002]", cleaner.Run("0912 345 678 và 0987 654 321").CleanedText);
    }

    [Fact]
    public void ToString_Result_DoesNotRevealAnyText()
    {
        TextCleanResult result = CreateCleaner().Run(PipelineTestData.MockupText);

        string printed = result.ToString();

        foreach (string secret in new[] { "0912 345 678", "nguyen.thu.ha@gmail.com", "001095012345", "987 654 321", "ketoan@minhphat.com.vn", "1900 6868", "Nguyễn", "[SĐT_001]" })
        {
            Assert.DoesNotContain(secret, printed);
        }
    }

    [Fact]
    public void Clean_ResultAndFindings_NeverHoldOriginalValuesOutsideAllowed()
    {
        TextCleanResult result = CreateCleaner().Run(PipelineTestData.MockupText);

        Assert.DoesNotContain("0912", result.CleanedText);
        Assert.DoesNotContain("001095012345", result.CleanedText);
        Assert.DoesNotContain("gmail", result.CleanedText);
        Assert.All(result.Allowed, finding => Assert.DoesNotContain(finding.Value, finding.ToString()));
    }

    [Fact]
    public void Constructor_NullProfile_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new TextCleaner(null!));
    }

    [Fact]
    public void Clean_NullText_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => CreateCleaner().Run(null!));
    }

    [Fact]
    public void UpdateProfile_NullProfile_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => CreateCleaner().UpdateProfile(null!));
    }
}
