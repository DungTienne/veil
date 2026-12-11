using System.Text.Json.Serialization;

namespace Veil.Core.Model;

/// <summary>Base type of all detection rules stored in a <see cref="Profile"/>. Serialized with a <c>type</c> discriminator.</summary>
/// <param name="Id">Stable identifier of the rule.</param>
/// <param name="Name">Display name of the rule.</param>
/// <param name="Enabled">Whether the rule takes part in scanning.</param>
/// <param name="Redaction">How values matched by this rule are replaced.</param>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(BuiltInRule), "builtIn")]
[JsonDerivedType(typeof(KeywordRule), "keyword")]
[JsonDerivedType(typeof(PatternRule), "pattern")]
[JsonDerivedType(typeof(ColumnRule), "column")]
[JsonDerivedType(typeof(RowConditionRule), "rowCondition")]
[JsonDerivedType(typeof(LabelRule), "label")]
public abstract record Rule(string Id, string Name, bool Enabled, RedactionOptions Redaction);
