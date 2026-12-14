using Veil.App.ViewModels.Review;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Xunit;
using static Veil.App.Tests.ViewModels.Review.ReviewTestData;

namespace Veil.App.Tests.ViewModels.Review;

/// <summary>The preview of the result: its delay, the numbering, and that an old result never replaces a newer one.</summary>
public sealed class ReviewViewModelPreviewTests : IDisposable
{
    private ReviewHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    [Fact]
    public async Task Preview_AfterADecision_WaitsForTheDelayAsync()
    {
        var clock = new ManualTimeProvider();
        _harness = await ReviewHarness.LoadedAsync(SampleFiles(), debounce: TimeSpan.FromMilliseconds(300), time: clock);
        ReviewViewModel review = _harness.ViewModel;
        Assert.Equal("[SĐT_002]", review.FilteredGroups[5].PreviewText);

        review.FilteredGroups[0].IsChecked = false;

        // The skipped row changes at once, the numbering of the others follows after 0.3 s.
        Assert.Equal("Giữ nguyên", review.FilteredGroups[0].PreviewText);
        clock.Advance(TimeSpan.FromMilliseconds(299));
        Assert.Equal("[SĐT_002]", review.FilteredGroups[5].PreviewText);

        clock.Advance(TimeSpan.FromMilliseconds(1));
        await _harness.IdleAsync();

        Assert.Equal("[SĐT_001]", review.FilteredGroups[5].PreviewText);
    }

    [Fact]
    public async Task Preview_AnotherChangeInsideTheDelay_RestartsItAsync()
    {
        var clock = new ManualTimeProvider();
        int calls = 0;
        PreviewCompute compute = (profile, items, overrides) =>
        {
            Interlocked.Increment(ref calls);
            return ReviewPreview.Compute(profile, items, overrides);
        };
        _harness = await ReviewHarness.LoadedAsync(SampleFiles(), debounce: TimeSpan.FromMilliseconds(300), time: clock, compute: compute);
        ReviewViewModel review = _harness.ViewModel;
        int afterLoad = calls;

        review.FilteredGroups[0].IsChecked = false;
        clock.Advance(TimeSpan.FromMilliseconds(200));
        review.FilteredGroups[1].IsChecked = false;
        clock.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal(afterLoad, calls);

        clock.Advance(TimeSpan.FromMilliseconds(100));
        await _harness.IdleAsync();

        Assert.Equal(afterLoad + 1, calls);
        Assert.Equal("[SĐT_001]", review.FilteredGroups[5].PreviewText);
    }

    [Fact]
    public async Task Preview_AResultThatCameTooLate_IsDiscardedAsync()
    {
        var release = new TaskCompletionSource();
        PreviewCompute compute = (profile, items, overrides) =>
        {
            // The calls are told apart by what they were asked: 11 places at the start, 8 after the first change, 7 after the second.
            int places = items.Sum(item => item.Approved.Count);
            string marker = places switch
            {
                11 => "initial",
                8 => "slow",
                _ => "latest",
            };
            if (places == 8)
            {
                // The preview of the first change is slow: the one of the second change overtakes it.
                release.Task.Wait(TestContext.Current.CancellationToken);
            }

            return items
                .SelectMany(item => item.Approved)
                .Select(ValueGroupKey.For)
                .Distinct()
                .ToDictionary(key => key, _ => marker);
        };
        _harness = await ReviewHarness.LoadedAsync(SampleFiles(), compute: compute);
        ReviewViewModel review = _harness.ViewModel;
        Assert.Equal("initial", review.FilteredGroups[0].PreviewText);

        review.FilteredGroups[1].IsChecked = false;
        Task slow = review.WhenIdleAsync();
        review.FilteredGroups[2].IsChecked = false;
        await review.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.Equal("latest", review.FilteredGroups[0].PreviewText);

        release.SetResult();
        await slow.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal("latest", review.FilteredGroups[0].PreviewText);
    }
    [Fact]
    public async Task Preview_FailingComputation_KeepsTheLastResultAsync()
    {
        int calls = 0;
        PreviewCompute compute = (profile, items, overrides) =>
            ++calls == 1 ? ReviewPreview.Compute(profile, items, overrides) : throw new InvalidOperationException("boom");
        _harness = await ReviewHarness.LoadedAsync(SampleFiles(), compute: compute);
        ReviewViewModel review = _harness.ViewModel;

        review.FilteredGroups[1].IsChecked = false;
        await _harness.IdleAsync();

        Assert.Equal("[SĐT_001]", review.FilteredGroups[0].PreviewText);
    }

    [Fact]
    public async Task Preview_OnePlaceLeft_ShowsTheFirstPlaceThatIsReplacedAsync()
    {
        _harness = await ReviewHarness.LoadedAsync(SampleFiles());
        ReviewViewModel review = _harness.ViewModel;
        review.SelectedGroup = review.FilteredGroups[0];

        // Only the paragraph of the document keeps being replaced: the pseudonym number does not change.
        review.SelectedGroup.Occurrences[0].IsChecked = false;
        review.SelectedGroup.Occurrences[1].IsChecked = false;
        review.SelectedGroup.Occurrences[2].IsChecked = false;
        await _harness.IdleAsync();

        Assert.Equal(ValueGroupState.Partial, review.SelectedGroup.State);
        Assert.Equal("[SĐT_001]", review.SelectedGroup.PreviewText);
    }
}
