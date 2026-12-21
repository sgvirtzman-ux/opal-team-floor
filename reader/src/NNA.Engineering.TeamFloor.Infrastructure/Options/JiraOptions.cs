namespace NNA.Engineering.TeamFloor.Infrastructure.Options;

/// <summary>The <c>Jira</c> settings: which site, as whom, and which tickets.</summary>
public sealed class JiraOptions
{
    public const string Section = "Jira";

    /// <summary><c>https://&lt;name&gt;.atlassian.net</c>, no path.</summary>
    public string Site { get; set; } = string.Empty;

    /// <summary>The service account's email.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>The service account's API token. A secret: never logged, never in an error. Key Vault in Azure.</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>The Jira project keys the factories work in, like <c>PROJ</c> and <c>OPS</c>.</summary>
    public IList<string> Projects { get; } = [];

    /// <summary>The "Factory stage" field as JQL names it: its name, or <c>cf[12345]</c>.</summary>
    public string StageField { get; set; } = string.Empty;

    /// <summary>The issue property the factories write.</summary>
    public string PropertyKey { get; set; } = "opal.factory.job";
}
