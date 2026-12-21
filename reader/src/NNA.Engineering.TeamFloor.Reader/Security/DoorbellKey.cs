using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace NNA.Engineering.TeamFloor.Reader.Security;

/// <summary>The shared key that Jira Automation sends to ring the doorbell. Bound from the <c>Doorbell</c> section.</summary>
public sealed class DoorbellOptions
{
    public const string Section = "Doorbell";

    /// <summary>Secret: a Key Vault reference in App Service; never logged or shown.</summary>
    [Required(ErrorMessage = "Doorbell:Key is not set")]
    [MinLength(32, ErrorMessage = "Doorbell:Key must be at least 32 characters")]
    public string Key { get; set; } = "";
}

/// <summary>
/// Authenticates a request that carries the doorbell key in <c>X-Doorbell-Key</c>, compared in constant
/// time. Anything else is anonymous, and the endpoints that need the key answer 401.
/// </summary>
internal sealed class DoorbellKeyHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> schemeOptions,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IOptions<DoorbellOptions> doorbell)
    : AuthenticationHandler<AuthenticationSchemeOptions>(schemeOptions, logger, encoder)
{
    public const string SchemeName = "DoorbellKey";
    public const string Header = "X-Doorbell-Key";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(Header, out var given) || given.Count != 1 || !Matches(given[0]!, doorbell.Value.Key))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "doorbell")], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }

    // Hash both first so the comparison takes the same time whatever the lengths.
    internal static bool Matches(string given, string expected) =>
        expected.Length > 0 && CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(given)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
}
