using Veil.Core.Model;

namespace Veil.App.ViewModels.Review;

/// <summary>One place a value was found: the finding and the position of its file in the review.</summary>
/// <param name="FileIndex">Position of the file in the list of files of the review (the export order).</param>
/// <param name="Finding">The finding.</param>
internal readonly record struct OccurrenceRef(int FileIndex, Finding Finding);
