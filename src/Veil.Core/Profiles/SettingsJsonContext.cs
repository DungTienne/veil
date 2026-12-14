using System.Text.Json.Serialization;

namespace Veil.Core.Profiles;

/// <summary>Source-generated JSON metadata for <see cref="AppSettings"/> (camelCase, string enums, indented).</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(RecentFile))]
public sealed partial class SettingsJsonContext : JsonSerializerContext
{
}
