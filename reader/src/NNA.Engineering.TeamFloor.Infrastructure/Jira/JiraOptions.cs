using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace NNA.Engineering.TeamFloor.Infrastructure.Jira;

/// <summary>Where and how to read Jira. Bound from the <c>Jira</c> section.</summary>
public sealed class JiraOptions
{
    public const string Section = "Jira";

    /// <summary><c>https://&lt;name&gt;.atlassian.net</c>, with no path.</summary>
    public string Site { get; set; } = "";

    /// <summary>The read-only service account.</summary>
    public string Email { get; set; } = "";

    /// <summary>Its API token. Secret: a Key Vault reference in App Service; never logged or shown.</summary>
    public string ApiToken { get; set; } = "";

    /// <summary>The project keys the factories work in, comma-separated (<c>PROJ,OPS</c>).</summary>
    public string Projects { get; set; } = "";

    /// <summary>The "Factory stage" field as JQL names it: its name, or <c>cf[&lt;id&gt;]</c>.</summary>
    public string StageField { get; set; } = "";

    /// <summary>The issue property Opal writes.</summary>
    public string PropertyKey { get; set; } = "opal.factory.job";

    /// <summary>The first retry's wait when Jira doesn't say how long to wait; doubled each time. Tests shorten it.</summary>
    internal TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(1);

    public string SiteRoot => Site.TrimEnd('/');

    public IReadOnlyList<string> ProjectKeys =>
        Projects.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}

/// <summary>
/// Refuses settings that are missing or could change the meaning of the JQL. Messages name the setting,
/// never its value.
/// </summary>
internal sealed partial class JiraOptionsValidator : IValidateOptions<JiraOptions>
{
    [GeneratedRegex(@"^https://[A-Za-z0-9.-]+(:[0-9]+)?/?\z|^http://(127\.0\.0\.1|localhost)(:[0-9]+)?/?\z", RegexOptions.CultureInvariant, 100)]
    private static partial Regex SitePattern();

    [GeneratedRegex(@"^[A-Z][A-Z0-9_]{1,19}\z", RegexOptions.CultureInvariant, 100)]
    private static partial Regex ProjectKey();

    [GeneratedRegex(@"^(cf\[[0-9]+\]|[A-Za-z0-9 _.-]{1,80})\z", RegexOptions.CultureInvariant, 100)]
    private static partial Regex StageField();

    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,255}\z", RegexOptions.CultureInvariant, 100)]
    private static partial Regex PropertyKey();

    public ValidateOptionsResult Validate(string? name, JiraOptions o)
    {
        var errors = new List<string>();
        if (!SitePattern().IsMatch(o.Site))
        {
            errors.Add("Jira:Site must be an https:// address with no path");
        }
        if (string.IsNullOrWhiteSpace(o.Email))
        {
            errors.Add("Jira:Email is not set");
        }
        if (string.IsNullOrWhiteSpace(o.ApiToken))
        {
            errors.Add("Jira:ApiToken is not set");
        }
        if (o.ProjectKeys.Count == 0 || o.ProjectKeys.Any(k => !ProjectKey().IsMatch(k)))
        {
            errors.Add("Jira:Projects must be Jira project keys, comma-separated (like PROJ,OPS)");
        }
        if (!StageField().IsMatch(o.StageField))
        {
            errors.Add("Jira:StageField must be the field's name or cf[<id>]");
        }
        if (!PropertyKey().IsMatch(o.PropertyKey))
        {
            errors.Add("Jira:PropertyKey has characters a property key can't have");
        }
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
