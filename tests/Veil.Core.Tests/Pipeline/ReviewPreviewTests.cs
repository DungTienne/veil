using Veil.Core.Documents;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

/// <summary>The preview of the replacements of the review screen. The comparison with a real export is in <see cref="ApplyServiceTests"/>. All values are fake.</summary>
public sealed class ReviewPreviewTests
{
    private const string Phone1 = "0912345678";
    private const string Phone2 = "0987654321";
    private const string Email1 = "a.nguyen@example.com";

    private static Finding Find(string value, int line, FindingKind kind = FindingKind.Phone, string ruleId = "builtin.phone", string path = "a") =>
        new(new TextLocation(path, line), 0, value.Length, kind, value, Confidence.High, ruleId);

    private static FileScanResult File(string path, IReadOnlyList<Finding> findings, FileScanState status = FileScanState.Scanned) =>
        new(path, status == FileScanState.Scanned ? DocumentSource.FromText("x") : null, null, status, null, findings, 0, [], [], null, new Dictionary<FindingKind, int>(), TimeSpan.Zero);

    private static FileExportItem All(FileScanResult file) => new(file, file.Findings);

    private static ValueGroupKey Group(Finding finding) => ValueGroupKey.For(finding);

    [Fact]
    public void Compute_ApprovedFindings_GivesTheTextOfTheFirstOccurrenceOfEachGroup()
    {
        Finding[] findings = [Find(Phone1, 0), Find(Email1, 1, FindingKind.Email, "builtin.email"), Find(Phone2, 2), Find("+84 912 345 678", 3)];

        IReadOnlyDictionary<ValueGroupKey, string> preview = ReviewPreview.Compute(PipelineTestData.Default(), [All(File("a", findings))]);

        Assert.Equal(3, preview.Count);
        Assert.Equal("[SĐT_001]", preview[Group(findings[0])]);
        Assert.Equal("[EMAIL_001]", preview[Group(findings[1])]);
        Assert.Equal("[SĐT_002]", preview[Group(findings[2])]);
        Assert.Equal("[SĐT_001]", preview[Group(findings[3])]);
    }

    [Fact]
    public void Compute_NumbersFollowFileOrderThenFindingOrder()
    {
        Finding inFirst = Find(Phone1, 0, path: "a");
        Finding inSecond = Find(Phone2, 0, path: "b");

        var preview = ReviewPreview.Compute(PipelineTestData.Default(), [All(File("b", [inSecond])), All(File("a", [inFirst]))]);

        Assert.Equal("[SĐT_001]", preview[Group(inSecond)]);
        Assert.Equal("[SĐT_002]", preview[Group(inFirst)]);
    }

    [Fact]
    public void Compute_ValueNotApproved_IsAbsentAndLaterValuesAreNumberedAgain()
    {
        Finding[] findings = [Find(Phone1, 0), Find(Phone2, 1)];
        var item = new FileExportItem(File("a", findings), [findings[1]]);

        var preview = ReviewPreview.Compute(PipelineTestData.Default(), [item]);

        Assert.False(preview.ContainsKey(Group(findings[0])));
        Assert.Equal("[SĐT_001]", preview[Group(findings[1])]);
    }

    [Fact]
    public void Compute_ApprovedCopyWithoutContext_CountsAsTheSameFinding()
    {
        Finding scanned = Find(Phone1, 0) with { Context = new FindingContext("a", "b") };
        var item = new FileExportItem(File("a", [scanned]), [Find(Phone1, 0)]);

        var preview = ReviewPreview.Compute(PipelineTestData.Default(), [item]);

        Assert.Equal("[SĐT_001]", Assert.Single(preview).Value);
    }

    [Fact]
    public void Compute_FileThatWasNotScanned_TakesNoPartInTheNumbering()
    {
        Finding lost = Find(Phone1, 0, path: "failed");
        Finding kept = Find(Phone2, 0, path: "ok");

        var preview = ReviewPreview.Compute(PipelineTestData.Default(), [All(File("failed", [lost], FileScanState.Failed)), All(File("ok", [kept]))]);

        Assert.Equal("[SĐT_001]", Assert.Single(preview).Value);
        Assert.Equal(Group(kept), Assert.Single(preview).Key);
    }

    [Fact]
    public void Compute_Overrides_ChangeTheTextOfThatValueOnly()
    {
        Finding[] findings = [Find(Phone1, 0), Find(Phone2, 1)];
        var overrides = new Dictionary<ValueGroupKey, RedactionOptions> { [Group(findings[0])] = new(RedactionMethod.MaskPartial) };

        var preview = ReviewPreview.Compute(PipelineTestData.Default(), [All(File("a", findings))], overrides);

        Assert.Equal("091****678", preview[Group(findings[0])]);
        Assert.Equal("[SĐT_001]", preview[Group(findings[1])]);
    }

    [Fact]
    public void Compute_FakeMethod_GivesAnExampleOfTheSameShapeThatIsRepeatableWithASeed()
    {
        Profile profile = PipelineTestData.OnlyRules(PipelineTestData.BuiltIn("builtin.phone", FindingKind.Phone, RedactionMethod.Fake));
        Finding finding = Find(Phone1, 0);
        FileExportItem[] items = [All(File("a", [finding]))];

        string one = ReviewPreview.Compute(profile, items, random: new Random(5))[Group(finding)];
        string again = ReviewPreview.Compute(profile, items, random: new Random(5))[Group(finding)];

        Assert.Equal(one, again);
        Assert.NotEqual(Phone1, one);
        Assert.Equal(Phone1.Length, one.Length);
    }

    [Fact]
    public void Compute_ApprovedFindingThatIsNotInTheFile_Throws()
    {
        var item = new FileExportItem(File("a", [Find(Phone1, 0)]), [Find(Phone2, 7)]);

        var exception = Assert.Throws<ArgumentException>(() => ReviewPreview.Compute(PipelineTestData.Default(), [item]));

        Assert.DoesNotContain(Phone2, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Compute_NothingApproved_ReturnsEmpty()
    {
        Assert.Empty(ReviewPreview.Compute(PipelineTestData.Default(), [new FileExportItem(File("a", [Find(Phone1, 0)]), [])]));
        Assert.Empty(ReviewPreview.Compute(PipelineTestData.Default(), []));
    }

    [Fact]
    public void Compute_RuleNotInTheProfile_Throws()
    {
        var item = All(File("a", [Find(Phone1, 0, ruleId: "gone")]));

        Assert.Throws<InvalidOperationException>(() => ReviewPreview.Compute(PipelineTestData.Default(), [item]));
    }

    [Fact]
    public void Compute_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => ReviewPreview.Compute(null!, []));
        Assert.Throws<ArgumentNullException>(() => ReviewPreview.Compute(PipelineTestData.Default(), null!));
        Assert.Throws<ArgumentNullException>(() => ReviewPreview.Compute(PipelineTestData.Default(), [null!]));
    }

    [Fact]
    public void Compute_ManyFindings_RunsInOnePassQuickly()
    {
        // 200,000 findings of 20,000 distinct values: the preview must stay far below a second.
        Finding[] findings =
        [
            .. Enumerable.Range(0, 200_000).Select(index => Find($"09{index % 20_000:D8}", index)),
        ];
        FileExportItem[] items = [All(File("a", findings))];

        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        var preview = ReviewPreview.Compute(PipelineTestData.Default(), items);
        TimeSpan elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started);

        Assert.Equal(20_000, preview.Count);
        Assert.True(elapsed < TimeSpan.FromSeconds(5), $"Took {elapsed}.");
    }
}
