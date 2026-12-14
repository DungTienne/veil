using Veil.Core.Model;

namespace Veil.App.ViewModels.Review;

/// <summary>
/// What the user decided about a value, kept when the review is built again (for example after more files were added), so
/// that no decision is lost. A value that was left as it was by default has no decision.
/// </summary>
/// <param name="DefaultSelected">Whether the places of the value are replaced unless they are listed in <paramref name="Exceptions"/>.</param>
/// <param name="Exceptions">The findings whose choice is the opposite of <paramref name="DefaultSelected"/>, compared by reference; null for none.</param>
/// <param name="Override">The redaction options the user chose for the value, or null.</param>
internal sealed record GroupDecision(bool DefaultSelected, IReadOnlyCollection<Finding>? Exceptions, RedactionOptions? Override);
