namespace Veil.Core.Model;

/// <summary>A value that must never be reported, such as a public hotline number.</summary>
/// <param name="Value">The value to ignore. Matching is normalized by the detection layer.</param>
/// <param name="Note">Optional reminder of why the value is allowed.</param>
public sealed record AllowlistEntry(string Value, string? Note = null);
