using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Veil.Core.Model;

namespace Veil.Core.Profiles;

/// <summary>Outcome of reading a versioned JSON document.</summary>
internal enum JsonReadStatus
{
    /// <summary>The document was read.</summary>
    Ok,

    /// <summary>The document is not valid JSON or does not have the expected shape.</summary>
    Corrupted,

    /// <summary>The document declares a schema version newer than this build understands.</summary>
    NewerVersion,
}

/// <summary>
/// Shared JSON reading and writing for profiles and settings. Output keeps non-ASCII text (Vietnamese) readable
/// instead of escaping it as <c>\uXXXX</c>; input accepts both forms.
/// </summary>
internal static class ProfileJson
{
    private static readonly byte[] _utf8Bom = [0xEF, 0xBB, 0xBF];

    // Copies the source-generated options (camelCase, string enums, indented) and only relaxes the encoder.
    private static readonly JsonSerializerOptions _profileOptions = CreateOptions(ProfileJsonContext.Default.Options);

    private static readonly JsonSerializerOptions _settingsOptions = CreateOptions(SettingsJsonContext.Default.Options);

    /// <summary>Gets the type info used to read and write <see cref="Profile"/>.</summary>
    internal static JsonTypeInfo<Profile> ProfileTypeInfo { get; } = (JsonTypeInfo<Profile>)_profileOptions.GetTypeInfo(typeof(Profile));

    /// <summary>Gets the type info used to read and write <see cref="AppSettings"/>.</summary>
    internal static JsonTypeInfo<AppSettings> SettingsTypeInfo { get; } = (JsonTypeInfo<AppSettings>)_settingsOptions.GetTypeInfo(typeof(AppSettings));

    /// <summary>Serializes a value to UTF-8 JSON (indented, no byte order mark).</summary>
    internal static byte[] Serialize<T>(T value, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.SerializeToUtf8Bytes(value, typeInfo);

    /// <summary>
    /// Reads a document whose root object may carry a <c>schemaVersion</c> number. A version above
    /// <paramref name="currentVersion"/> is reported before the rest is read, because a newer file may have a shape
    /// this build cannot parse.
    /// </summary>
    internal static JsonReadStatus TryRead<T>(byte[] content, JsonTypeInfo<T> typeInfo, int currentVersion, out T? value)
        where T : class
    {
        value = null;
        var span = content.AsSpan();
        if (span.StartsWith(_utf8Bom))
        {
            span = span[_utf8Bom.Length..];
        }

        try
        {
            using var document = JsonDocument.Parse(span.ToArray());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return JsonReadStatus.Corrupted;
            }

            if (root.TryGetProperty("schemaVersion", out var versionElement))
            {
                if (versionElement.ValueKind != JsonValueKind.Number || !versionElement.TryGetInt32(out var version))
                {
                    return JsonReadStatus.Corrupted;
                }

                if (version > currentVersion)
                {
                    return JsonReadStatus.NewerVersion;
                }
            }

            value = root.Deserialize(typeInfo);
            return value is null ? JsonReadStatus.Corrupted : JsonReadStatus.Ok;
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException)
        {
            // An unknown rule type discriminator surfaces as NotSupportedException; all of them mean "not a profile".
            return JsonReadStatus.Corrupted;
        }
    }

    private static JsonSerializerOptions CreateOptions(JsonSerializerOptions source) =>
        new(source) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
