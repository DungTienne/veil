using Veil.Core.Model;

namespace Veil.Core.Tests.Redaction;

/// <summary>Builders shared by the redaction tests. All values are fake.</summary>
internal static class RedactionTestData
{
    public static Finding Finding(FindingKind kind, string value) =>
        new(new TextLocation("doc", 0), 0, value.Length, kind, value, Confidence.High);
}
