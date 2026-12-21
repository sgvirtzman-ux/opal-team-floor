using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application;
using NNA.Engineering.TeamFloor.Application.Abstractions;
using NNA.Engineering.TeamFloor.Domain.Tickets;
using Polly.Timeout;

namespace NNA.Engineering.TeamFloor.Infrastructure.Jira;

/// <summary>
/// Reads Jira Cloud with one JQL search, a page at a time. It asks for two fields and one issue property,
/// and reads nothing else from the answer. Failures become <see cref="TicketSourceUnavailableException"/>
/// with a plain kind: never the token, the request, the response body or ticket text.
/// </summary>
internal sealed class JiraTicketSource(IHttpClientFactory clients, IOptions<JiraOptions> jira, IOptions<ReaderOptions> reader) : ITicketSource
{
    /// <summary>The named HttpClient, with the resilience pipeline, registered in DependencyInjection.</summary>
    public const string ClientName = "jira";

    public const string SearchPath = "rest/api/3/search/jql";
    public const int PageSize = 100;
    public const int MaxPages = 50; // 5,000 tickets: far more than a team's factories have open

    public string Site => jira.Value.SiteRoot;

    public async Task<IReadOnlyList<TicketRecord>> SearchAsync(CancellationToken cancellationToken)
    {
        var tickets = new List<TicketRecord>();
        string? token = null;
        for (var page = 0; page < MaxPages; page++)
        {
            using var doc = await PostAsync(token, cancellationToken);
            token = ReadPage(doc.RootElement, tickets);
            if (token is null)
            {
                return tickets;
            }
        }
        throw new TicketSourceUnavailableException("the search matched more tickets than the reader will read");
    }

    private async Task<JsonDocument> PostAsync(string? nextPageToken, CancellationToken cancellationToken)
    {
        var o = jira.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, SearchPath)
        {
            Content = new StringContent(SearchBody(o, nextPageToken), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{o.Email}:{o.ApiToken}")));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        HttpResponseMessage response;
        try
        {
            response = await clients.CreateClient(ClientName).SendAsync(request, cancellationToken);
        }
        catch (Exception e) when (e is HttpRequestException or TimeoutRejectedException
            || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new TicketSourceUnavailableException("Jira could not be reached");
        }
        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw Failure(response.StatusCode);
            }
            try
            {
                var body = await response.Content.ReadAsStreamAsync(cancellationToken);
                return await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
            }
            catch (JsonException)
            {
                throw new TicketSourceUnavailableException("Jira's answer was not JSON");
            }
        }
    }

    private string SearchBody(JiraOptions o, string? nextPageToken)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("jql", JqlBuilder.Build(o, reader.Value.DoneHideDays));
            json.WriteNumber("maxResults", PageSize);
            json.WriteStartArray("fields");
            json.WriteStringValue("summary");
            json.WriteStringValue("status");
            json.WriteEndArray();
            json.WriteStartArray("properties");
            json.WriteStringValue(o.PropertyKey);
            json.WriteEndArray();
            if (nextPageToken is not null)
            {
                json.WriteString("nextPageToken", nextPageToken);
            }
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>Adds the page's tickets; returns the next page's token, or null when this was the last.</summary>
    private string? ReadPage(JsonElement page, List<TicketRecord> tickets)
    {
        if (page.ValueKind != JsonValueKind.Object)
        {
            throw Shape();
        }
        if (page.TryGetProperty("issues", out var issues))
        {
            if (issues.ValueKind != JsonValueKind.Array)
            {
                throw Shape();
            }
            foreach (var issue in issues.EnumerateArray())
            {
                if (issue.ValueKind == JsonValueKind.Object)
                {
                    tickets.Add(Ticket(issue, jira.Value.PropertyKey));
                }
            }
        }
        var isLast = page.TryGetProperty("isLast", out var last) && last.ValueKind == JsonValueKind.True;
        var token = page.TryGetProperty("nextPageToken", out var next) && next.ValueKind == JsonValueKind.String ? next.GetString() : null;
        return isLast || string.IsNullOrEmpty(token) ? null : token;
    }

    // The four things the reader reads. Everything else in the issue is left where it is.
    private static TicketRecord Ticket(JsonElement issue, string propertyKey)
    {
        var fields = Object(issue, "fields");
        var status = fields is { } f ? Object(f, "status") : null;
        var properties = Object(issue, "properties");
        JsonElement? property = properties is { } p && p.TryGetProperty(propertyKey, out var value) ? value.Clone() : null;
        return new TicketRecord(String(issue, "key"), fields is { } fs ? String(fs, "summary") : null, status is { } s ? String(s, "name") : null, property);
    }

    private static JsonElement? Object(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

    private static string? String(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static TicketSourceUnavailableException Shape() => new("Jira's answer had an unexpected shape");

    private static TicketSourceUnavailableException Failure(HttpStatusCode status) => new(status switch
    {
        HttpStatusCode.Unauthorized => "not signed in (check the service account's token)",
        HttpStatusCode.Forbidden => "not allowed to read these projects",
        HttpStatusCode.BadRequest => "Jira rejected the search (check Jira:Projects and Jira:StageField)",
        HttpStatusCode.TooManyRequests => "rate limited",
        _ => "Jira answered with an error",
    }, (int)status);
}
