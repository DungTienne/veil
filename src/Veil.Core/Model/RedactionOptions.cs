namespace Veil.Core.Model;

/// <summary>The chosen way to redact a value, with its optional parameter.</summary>
/// <param name="Method">The redaction method.</param>
/// <param name="Label">Label or pseudonym prefix (for example <c>SĐT</c>), used by label and pseudonym methods.</param>
public sealed record RedactionOptions(RedactionMethod Method, string? Label = null);
