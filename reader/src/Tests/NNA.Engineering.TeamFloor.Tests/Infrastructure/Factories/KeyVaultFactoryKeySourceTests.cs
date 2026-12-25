using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Azure.Core;
using Azure.Core.Pipeline;
using Azure.Security.KeyVault.Secrets;
using NNA.Engineering.TeamFloor.Application.Common.Exceptions;
using NNA.Engineering.TeamFloor.Infrastructure.Factories;

namespace NNA.Engineering.TeamFloor.Tests.Infrastructure.Factories;

/// <summary>
/// The factories' keys in Key Vault, against a stub HTTP transport that behaves like a vault as far as
/// the reader uses one: it challenges for a token, lists secrets and serves one.
/// </summary>
public sealed class KeyVaultFactoryKeySourceTests : IDisposable
{
    private const string Vault = "https://teamfloor.vault.azure.net";
    private const string AlexKey = "SENTINEL-alex-key-0123456789";

    private readonly StubVault _vault = new();

    [Theory]
    [InlineData("alex", "factory-key-616c6578")]
    [InlineData("Team A.1_x-y", "factory-key-5465616d20412e315f782d79")]
    public void A_factorys_secret_is_named_by_its_name_in_hex(string factory, string secret)
    {
        Assert.Equal(secret, KeyVaultFactoryKeySource.SecretName(factory));
        Assert.Equal(factory, KeyVaultFactoryKeySource.FactoryOf(secret));
    }

    [Theory]
    [InlineData("jira-token")]
    [InlineData("doorbell-key")]
    [InlineData("factory-key-")]
    [InlineData("factory-key-zz")]
    [InlineData("factory-key-616C6578")]     // not the spelling this reader writes
    [InlineData("factory-key-2e2e2f616c6578")]  // "../alex": not a factory's name
    public void Any_other_secret_is_no_factorys_key(string secret)
        => Assert.Null(KeyVaultFactoryKeySource.FactoryOf(secret));

    [Fact]
    public async Task It_reads_each_factorys_key_and_no_other_secret()
    {
        _vault.Add("jira-token", "SENTINEL-JIRA-TOKEN");
        _vault.Add(KeyVaultFactoryKeySource.SecretName("alex"), AlexKey);
        _vault.Add(KeyVaultFactoryKeySource.SecretName("Team A"), "a-key-for-team-a-000000");

        var keys = await Source().LoadAsync(CancellationToken.None);

        Assert.Equal(new Dictionary<string, string> { ["alex"] = AlexKey, ["Team A"] = "a-key-for-team-a-000000" }, keys);
        Assert.DoesNotContain(_vault.Requests, r => r.Contains("jira-token", StringComparison.Ordinal));
        Assert.All(_vault.Requests, r => Assert.StartsWith("GET " + Vault + "/secrets", r, StringComparison.Ordinal));  // it only reads
    }

    [Fact]
    public async Task A_disabled_secret_is_a_revoked_key_and_a_key_too_short_is_none()
    {
        _vault.Add(KeyVaultFactoryKeySource.SecretName("alex"), AlexKey, enabled: false);
        _vault.Add(KeyVaultFactoryKeySource.SecretName("sam"), "short");
        _vault.Add(KeyVaultFactoryKeySource.SecretName("kim"), "a-key-for-kim-0000000000");

        var keys = await Source().LoadAsync(CancellationToken.None);

        Assert.Equal(["kim"], keys.Keys);
        Assert.DoesNotContain(_vault.Requests, r => r.Contains(KeyVaultFactoryKeySource.SecretName("alex") + "/", StringComparison.Ordinal));  // never fetched
    }

    [Fact]
    public async Task A_key_is_fetched_again_only_when_its_secret_has_changed()
    {
        _vault.Add(KeyVaultFactoryKeySource.SecretName("alex"), AlexKey);
        _vault.Add(KeyVaultFactoryKeySource.SecretName("sam"), "a-key-for-sam-0000000000");
        var source = Source();
        await source.LoadAsync(CancellationToken.None);
        var fetches = _vault.Fetches;

        Assert.Equal(2, (await source.LoadAsync(CancellationToken.None)).Count);
        Assert.Equal(fetches, _vault.Fetches);

        _vault.Add(KeyVaultFactoryKeySource.SecretName("alex"), "a-new-key-for-alex-00000");  // reissued
        var keys = await source.LoadAsync(CancellationToken.None);
        Assert.Equal("a-new-key-for-alex-00000", keys["alex"]);
        Assert.Equal(fetches + 1, _vault.Fetches);
    }

    [Fact]
    public async Task A_failure_names_the_status_and_code_and_nothing_the_vault_said()
    {
        _vault.Add(KeyVaultFactoryKeySource.SecretName("alex"), AlexKey);
        _vault.FailWith = (HttpStatusCode.Forbidden, "Forbidden", "Caller is not authorized: SENTINEL-vault-message");

        var error = await Assert.ThrowsAsync<FactoryKeysException>(() => Source().LoadAsync(CancellationToken.None));

        Assert.Equal("Key Vault answered HTTP 403 Forbidden", error.Message);
        Assert.DoesNotContain("SENTINEL", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("fake-token", error.ToString(), StringComparison.Ordinal);
    }

    public void Dispose() => _vault.Dispose();

    private KeyVaultFactoryKeySource Source()
    {
        var clientOptions = new SecretClientOptions { Transport = new HttpClientTransport(new HttpClient(_vault)) };
        clientOptions.Retry.MaxRetries = 0;
        return new KeyVaultFactoryKeySource(KeyVaultFactoryKeySource.CreateClient(Vault, new FakeCredential(), clientOptions));
    }

    private sealed class FakeCredential : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
            => new("fake-token", DateTimeOffset.MaxValue);

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
            => ValueTask.FromResult(GetToken(requestContext, cancellationToken));
    }

    /// <summary>A vault, as far as these tests need one: its secrets, the next failure, and every request seen.</summary>
    private sealed class StubVault : HttpMessageHandler
    {
        private readonly Dictionary<string, (string Value, bool Enabled, int Updated)> _secrets = new(StringComparer.Ordinal);
        private int _clock = 1_800_000_000;

        public (HttpStatusCode Status, string Code, string Message)? FailWith { get; set; }

        public List<string> Requests { get; } = [];

        /// <summary>How many times a secret's value was asked for.</summary>
        public int Fetches { get; private set; }

        public void Add(string name, string value, bool enabled = true) => _secrets[name] = (value, enabled, ++_clock);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // As Key Vault does: no token, no answer but where to get one.
            if (request.Headers.Authorization is null)
            {
                var challenge = new HttpResponseMessage(HttpStatusCode.Unauthorized) { RequestMessage = request };
                challenge.Headers.TryAddWithoutValidation("WWW-Authenticate", "Bearer authorization=\"https://login.microsoftonline.com/72f988bf-86f1-41af-91ab-2d7cd011db47\", resource=\"https://vault.azure.net\"");
                return Task.FromResult(challenge);
            }

            Requests.Add($"{request.Method} {request.RequestUri!.GetLeftPart(UriPartial.Path)}");
            if (request.Headers.Authorization.Parameter != "fake-token")
            {
                return Task.FromResult(Json(HttpStatusCode.Unauthorized, Error("Unauthorized", "bad token"), request));
            }

            if (FailWith is var (status, code, message))
            {
                return Task.FromResult(Json(status, Error(code, message), request));
            }

            var path = request.RequestUri.AbsolutePath.Trim('/').Split('/');
            if (request.Method == HttpMethod.Get && path is ["secrets"])
            {
                var list = new JsonArray([.. _secrets.Select(s => (JsonNode)new JsonObject { ["id"] = $"{Vault}/secrets/{s.Key}", ["attributes"] = Attributes(s.Value.Enabled, s.Value.Updated) })]);
                return Task.FromResult(Json(HttpStatusCode.OK, new JsonObject { ["value"] = list, ["nextLink"] = null }, request));
            }

            if (request.Method == HttpMethod.Get && path is ["secrets", var name] && _secrets.TryGetValue(name, out var secret))
            {
                Fetches++;
                return Task.FromResult(secret.Enabled
                    ? Json(HttpStatusCode.OK, new JsonObject { ["value"] = secret.Value, ["id"] = $"{Vault}/secrets/{name}/v{secret.Updated}", ["attributes"] = Attributes(true, secret.Updated) }, request)
                    : Json(HttpStatusCode.Forbidden, Error("Forbidden", "Operation get is not allowed on a disabled secret."), request));
            }

            return Task.FromResult(Json(HttpStatusCode.NotFound, Error("SecretNotFound", "no such secret"), request));
        }

        private static JsonObject Attributes(bool enabled, int updated)
            => new() { ["enabled"] = enabled, ["created"] = 1_700_000_000, ["updated"] = updated, ["recoveryLevel"] = "Recoverable+Purgeable" };

        private static JsonObject Error(string code, string message)
            => new() { ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };

        private static HttpResponseMessage Json(HttpStatusCode status, JsonObject body, HttpRequestMessage request)
            => new(status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"), RequestMessage = request };
    }
}
