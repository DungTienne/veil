namespace Veil.Core.Redaction;

/// <summary>The well-known leading part of API keys and tokens, which says what kind of secret it is and is kept when masking or faking.</summary>
internal static class SecretPrefixes
{
    private const string BearerPrefix = "Bearer ";
    private const int SlackPrefixLength = 5;

    // Longer prefixes first, so "sk-ant-" is found before "sk-".
    private static readonly string[] _prefixes =
    [
        "AKIA", "ASIA", "ghp_", "gho_", "ghu_", "ghs_", "ghr_", "github_pat_", "AIza", "sk-ant-", "sk-proj-", "sk-", "sk_live_", "rk_live_", "sk_test_", "rk_test_", "eyJ",
    ];

    /// <summary>Finds the known prefix at the start of a secret.</summary>
    /// <param name="value">The secret as found in the document.</param>
    /// <returns>The length of the prefix in characters, or 0 when the secret has no known prefix.</returns>
    public static int LengthOf(string value)
    {
        foreach (string prefix in _prefixes)
        {
            if (value.StartsWith(prefix, StringComparison.Ordinal))
            {
                return prefix.Length;
            }
        }

        // Slack tokens: xoxa-, xoxb-, xoxp-, xoxr-, xoxs-.
        if (value.Length >= SlackPrefixLength
            && value.StartsWith("xox", StringComparison.Ordinal)
            && value[3] is 'a' or 'b' or 'p' or 'r' or 's'
            && value[4] == '-')
        {
            return SlackPrefixLength;
        }

        return value.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase) ? BearerPrefix.Length : 0;
    }
}
