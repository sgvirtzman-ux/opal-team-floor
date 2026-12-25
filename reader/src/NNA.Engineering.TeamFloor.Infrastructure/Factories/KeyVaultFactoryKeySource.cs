using System.Text;
using Azure;
using Azure.Core;
using Azure.Identity;
using Azure.Security.KeyVault.Secrets;
using NNA.Engineering.TeamFloor.Application.Common.Exceptions;
using NNA.Engineering.TeamFloor.Application.Common.Interfaces;
using NNA.Engineering.TeamFloor.Application.Factories;

namespace NNA.Engineering.TeamFloor.Infrastructure.Factories;

/// <summary>
/// The factories' keys as Key Vault secrets, one per factory, so one can be revoked alone:
/// disable its secret and that factory is turned away, while the others carry on. Read with the
/// app's managed identity, which needs Key Vault Secrets User on the vault.
/// </summary>
/// <remarks>
/// A secret is named <c>factory-key-</c> plus the factory's name in hex, because a secret's name
/// takes only letters, digits and dashes and ignores case, and a factory's name doesn't.
/// <c>infra/deploy.py key</c> writes them. Any other secret in the vault is left unread.
/// </remarks>
internal sealed class KeyVaultFactoryKeySource(SecretClient client) : IFactoryKeySource
{
    public const string Prefix = "factory-key-";

    /// <summary>Shorter than this isn't a key anyone should accept.</summary>
    public const int MinimumKeyLength = 16;

    // What was read last time, by secret: a key is fetched again only when its secret has changed.
    private readonly Dictionary<string, (DateTimeOffset? Updated, string Key)> _read = new(StringComparer.Ordinal);

    public static SecretClient CreateClient(string vaultUrl, TokenCredential credential, SecretClientOptions? clientOptions = null)
        => new(new Uri(vaultUrl), credential, clientOptions);

    public static string SecretName(string factory)
        => Prefix + Convert.ToHexStringLower(Encoding.UTF8.GetBytes(factory));

    /// <summary>The factory a secret is the key of, or null when the secret isn't a factory's key.</summary>
    public static string? FactoryOf(string secretName)
    {
        ArgumentNullException.ThrowIfNull(secretName);
        if (!secretName.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            var factory = Encoding.UTF8.GetString(Convert.FromHexString(secretName.AsSpan(Prefix.Length)));

            // Only the one spelling this class would have written: a name has exactly one secret.
            return FactoryName.IsValid(factory) && SecretName(factory) == secretName ? factory : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public async Task<IReadOnlyDictionary<string, string>> LoadAsync(CancellationToken cancellationToken)
    {
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        var seen = new Dictionary<string, (DateTimeOffset? Updated, string Key)>(StringComparer.Ordinal);
        try
        {
            await foreach (var secret in client.GetPropertiesOfSecretsAsync(cancellationToken).ConfigureAwait(false))
            {
                // A disabled secret is a revoked key.
                if (secret.Enabled != true || FactoryOf(secret.Name) is not { } factory)
                {
                    continue;
                }

                if (!_read.TryGetValue(secret.Name, out var known) || known.Updated != secret.UpdatedOn)
                {
                    var fetched = await client.GetSecretAsync(secret.Name, cancellationToken: cancellationToken).ConfigureAwait(false);
                    known = (secret.UpdatedOn, fetched.Value.Value);
                }

                seen[secret.Name] = known;
                if (known.Key is { Length: >= MinimumKeyLength })
                {
                    keys[factory] = known.Key;
                }
            }
        }
        catch (RequestFailedException e)
        {
            // The status and error code only: never Key Vault's message, which can echo the request.
            throw new FactoryKeysException(e.ErrorCode is { Length: > 0 } code ? $"Key Vault answered HTTP {e.Status} {code}" : $"Key Vault answered HTTP {e.Status}");
        }
        catch (AuthenticationFailedException)
        {
            throw new FactoryKeysException("can't sign in to Key Vault (check the app's managed identity)");
        }

        _read.Clear();
        foreach (var (name, known) in seen)
        {
            _read[name] = known;
        }

        return keys;
    }
}
