using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.Services;
using Veil.Core.Model;
using Veil.Core.Pipeline;

namespace Veil.App.ViewModels.Review;

/// <summary>Creates the review of a batch; the review needs the active profile (to save the allowlist) and a clock (for its delays).</summary>
public sealed class ReviewViewModelFactory
{
    private readonly IActiveProfileService _activeProfile;
    private readonly ISettingsService _settings;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ReviewViewModel> _logger;

    /// <summary>Initializes the factory.</summary>
    /// <param name="activeProfile">Saves the profile when values are added to the allowlist.</param>
    /// <param name="settings">Tells whether values start hidden on the review.</param>
    /// <param name="timeProvider">The clock of the delays of the search and of the preview.</param>
    /// <param name="logger">Receives counts only, never values.</param>
    public ReviewViewModelFactory(IActiveProfileService activeProfile, ISettingsService settings, TimeProvider timeProvider, ILogger<ReviewViewModel>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(activeProfile);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _activeProfile = activeProfile;
        _settings = settings;
        _timeProvider = timeProvider;
        _logger = logger ?? NullLogger<ReviewViewModel>.Instance;
    }

    /// <summary>Creates a review; call <see cref="ReviewViewModel.LoadAsync"/> to build its content.</summary>
    /// <param name="profile">The profile the files were scanned with.</param>
    /// <param name="results">The files that were scanned completely, in list order.</param>
    /// <returns>The review.</returns>
    public ReviewViewModel Create(Profile profile, IReadOnlyList<FileScanResult> results) =>
        new(profile, results, _activeProfile, _settings, _timeProvider, _logger);
}
