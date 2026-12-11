using System.Text.Json.Serialization;
using Veil.Core.Model;

namespace Veil.Core.Profiles;

/// <summary>Source-generated JSON metadata for <see cref="Profile"/> (camelCase, string enums, indented).</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    WriteIndented = true)]
[JsonSerializable(typeof(Profile))]
public sealed partial class ProfileJsonContext : JsonSerializerContext
{
}
