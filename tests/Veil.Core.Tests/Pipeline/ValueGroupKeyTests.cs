using Veil.Core.Model;
using Veil.Core.Pipeline;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

public sealed class ValueGroupKeyTests
{
    private static Finding Of(FindingKind kind, string value, string? ruleId = "r1") =>
        new(new TextLocation("text", 0), 0, value.Length, kind, value, Confidence.High, ruleId);

    [Fact]
    public void For_SpellingsOfOnePhoneNumber_GiveOneKey()
    {
        ValueGroupKey first = ValueGroupKey.For(Of(FindingKind.Phone, "0912 345 678"));

        Assert.Equal(first, ValueGroupKey.For(Of(FindingKind.Phone, "+84912345678")));
        Assert.Equal(first, ValueGroupKey.For(Of(FindingKind.Phone, "912345678")));
        Assert.Equal(first, ValueGroupKey.For(Of(FindingKind.Phone, "0912.345.678")));
    }

    [Fact]
    public void For_EmailsThatDifferInCase_GiveOneKey()
    {
        Assert.Equal(
            ValueGroupKey.For(Of(FindingKind.Email, "A.Nguyen@Example.com")),
            ValueGroupKey.For(Of(FindingKind.Email, " a.nguyen@example.com ")));
    }

    [Fact]
    public void For_SameValueFromAnotherRule_GivesAnotherKey()
    {
        Assert.NotEqual(
            ValueGroupKey.For(Of(FindingKind.Phone, "0912345678", "r1")),
            ValueGroupKey.For(Of(FindingKind.Phone, "0912345678", "r2")));
    }

    [Fact]
    public void For_SameDigitsOfAnotherKind_GiveAnotherKey()
    {
        Assert.NotEqual(
            ValueGroupKey.For(Of(FindingKind.CitizenId, "001095012345")),
            ValueGroupKey.For(Of(FindingKind.Custom, "001095012345")));
    }

    [Fact]
    public void For_FindingWithoutRule_KeepsNullRuleId()
    {
        ValueGroupKey key = ValueGroupKey.For(Of(FindingKind.Phone, "0912345678", ruleId: null));

        Assert.Null(key.RuleId);
        Assert.Equal(FindingKind.Phone, key.Kind);
        Assert.Equal("0912345678", key.Key);
    }

    [Fact]
    public void For_NullFinding_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ValueGroupKey.For(null!));
    }

    [Fact]
    public void ToString_Key_DoesNotContainTheValue()
    {
        string text = ValueGroupKey.For(Of(FindingKind.Email, "secret.person@example.com", "builtin.email")).ToString();

        Assert.DoesNotContain("secret", text, StringComparison.Ordinal);
        Assert.Contains("Kind = Email", text, StringComparison.Ordinal);
        Assert.Contains("RuleId = builtin.email", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Key_AsDictionaryKey_FindsAnotherSpellingOfTheValue()
    {
        var table = new Dictionary<ValueGroupKey, string> { [ValueGroupKey.For(Of(FindingKind.Phone, "0912 345 678"))] = "x" };

        Assert.True(table.ContainsKey(ValueGroupKey.For(Of(FindingKind.Phone, "+84 912 345 678"))));
    }
}
