namespace NNA.Engineering.TeamFloor.Infrastructure.Jira.Models;

/// <summary>The body of <c>POST /rest/api/3/search/jql</c>. Wire models never leave Infrastructure.</summary>
internal sealed record JiraSearchRequest(
    string Jql,
    int MaxResults,
    IReadOnlyList<string> Fields,
    IReadOnlyList<string> Properties,
    string? NextPageToken);
