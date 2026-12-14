using Veil.Core.Model;
using Veil.Core.Pipeline;

namespace Veil.App.ViewModels.Review;

/// <summary>Computes what each value would be replaced with; the real one is <see cref="ReviewPreview.Compute"/>, tests substitute their own.</summary>
/// <param name="profile">The profile of the scan.</param>
/// <param name="items">The files in export order with their approved findings.</param>
/// <param name="overrides">The methods chosen for single values, or null.</param>
/// <returns>The replacement of the first replaced place of every value that has one.</returns>
internal delegate IReadOnlyDictionary<ValueGroupKey, string> PreviewCompute(
    Profile profile,
    IReadOnlyList<FileExportItem> items,
    IReadOnlyDictionary<ValueGroupKey, RedactionOptions>? overrides);
