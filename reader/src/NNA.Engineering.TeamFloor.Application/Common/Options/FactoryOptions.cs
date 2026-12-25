namespace NNA.Engineering.TeamFloor.Application.Common.Options;

/// <summary>The <c>Factories</c> settings: where the keys for <c>POST /heartbeat</c> come from.</summary>
public sealed class FactoryOptions
{
    public const string Section = "Factories";

    /// <summary>
    /// The Key Vault holding one secret per factory, like <c>https://&lt;name&gt;.vault.azure.net/</c>.
    /// Empty to take the keys from <see cref="Keys"/> instead.
    /// </summary>
    public string KeyVaultUrl { get; set; } = string.Empty;

    /// <summary>How long the keys are kept before they are read again, in seconds (10–3600). A new or revoked key counts within this.</summary>
    public int KeyRefreshSeconds { get; set; } = 120;

    /// <summary>For local runs: each factory's key by its name. Secrets: user secrets, never a file in the repo.</summary>
    public IDictionary<string, string> Keys { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
}
