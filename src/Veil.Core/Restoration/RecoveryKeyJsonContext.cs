using System.Text.Json.Serialization;

namespace Veil.Core.Restoration;

/// <summary>The part of a recovery key that is encrypted: the source file names and the entries.</summary>
/// <param name="SourceFileNames">File names of the sources.</param>
/// <param name="Entries">Pseudonym to what it replaced.</param>
internal sealed record RecoveryKeyPayload(List<string> SourceFileNames, Dictionary<string, RecoveryEntry> Entries);

/// <summary>Source-generated JSON metadata for <see cref="RecoveryKeyPayload"/> (camelCase, string enums, compact).</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(RecoveryKeyPayload))]
internal sealed partial class RecoveryKeyJsonContext : JsonSerializerContext
{
}
