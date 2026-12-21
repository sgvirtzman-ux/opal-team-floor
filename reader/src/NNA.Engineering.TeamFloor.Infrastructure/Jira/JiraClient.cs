using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application.Common.Exceptions;
using NNA.Engineering.TeamFloor.Application.Common.Interfaces;
using NNA.Engineering.TeamFloor.Application.Common.Models;
using NNA.Engineering.TeamFloor.Application.Common.Options;
using NNA.Engineering.TeamFloor.Infrastructure.Jira.Models;
using NNA.Engineering.TeamFloor.Infrastructure.Options;

namespace NNA.Engineering.TeamFloor.Infrastructure.Jira;

/// <summary>
/// A read-only Jira Cloud client: one JQL search, with one issue property. It asks for two fields
/// (summary, status) and one property, and reads nothing else from what comes back. Errors carry a
/// kind and an HTTP status, never the token, the request or the response body.
/// </summary>
/// <remarks>
/// It takes <see cref="IHttpClientFactory"/> rather than a typed client, so that it is registered as a plain
/// public type: Wolverine generates its handlers' code from constructors, and refuses an opaque factory
/// registration or a type it can't see.
/// </remarks>
public sealed class JiraClient(
    IHttpClientFactory httpClients,
    IOptions<JiraOptions> jiraOptions,
    IOptions<SnapshotOptions> snapshotOptions,
    IRetryDelay delay) : IJiraClient
{
    public const string HttpClientName = "jira";
    public const string SearchPath = "rest/api/3/search/jql";
    public const int PageSize = 100;
    public const int MaxPages = 50;      // 5,000 tickets: far more than a team's factories have open
    public const int MaxRetries = 3;
    public static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(30);

    private static readonly string[] Fields = ["summary", "status"];

    private static readonly JsonSerializerOptions WireJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly HttpClient _http = httpClients.CreateClient(HttpClientName);

    public string Site => jiraOptions.Value.Site;

    public async Task<IReadOnlyList<FactoryTicket>> SearchAsync(CancellationToken cancellationToken)
    {
        var jira = jiraOptions.Value;
        var jql = JiraQuery.For(jira, snapshotOptions.Value.DoneHideDays);
        var tickets = new List<FactoryTicket>();
        string? pageToken = null;

        for (var page = 0; page < MaxPages; page++)
        {
            var body = new JiraSearchRequest(jql, PageSize, Fields, [jira.PropertyKey], pageToken);
            using var answer = await PostAsync(body, cancellationToken).ConfigureAwait(false);
            var root = answer.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || (root.TryGetProperty("issues", out var issues) && issues.ValueKind != JsonValueKind.Array))
            {
                throw new JiraReadException("Jira's answer had an unexpected shape");
            }

            if (root.TryGetProperty("issues", out issues))
            {
                foreach (var issue in issues.EnumerateArray())
                {
                    if (issue.ValueKind == JsonValueKind.Object)
                    {
                        tickets.Add(ReadTicket(issue, jira.PropertyKey));
                    }
                }
            }

            pageToken = root.TryGetProperty("nextPageToken", out var next) && next.ValueKind == JsonValueKind.String
                ? next.GetString()
                : null;
            var isLast = root.TryGetProperty("isLast", out var last) && last.ValueKind == JsonValueKind.True;
            if (string.IsNullOrEmpty(pageToken) || isLast)
            {
                return tickets;
            }
        }

        throw new JiraReadException("the search matched more tickets than the reader will read");
    }

    // The key, the summary, the status's name and the one property: nothing else is read.
    private static FactoryTicket ReadTicket(JsonElement issue, string propertyKey)
    {
        var fields = Object(issue, "fields");
        var status = fields is { } f ? Object(f, "status") : null;
        var properties = Object(issue, "properties");
        JsonElement? property = properties is { } p && p.TryGetProperty(propertyKey, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.Clone()
            : null;
        return new FactoryTicket(
            String(issue, "key"),
            fields is { } fs ? String(fs, "summary") : null,
            status is { } s ? String(s, "name") : null,
            property);
    }

    private static JsonElement? Object(JsonElement parent, string name)
        => parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

    private static string? String(JsonElement parent, string name)
        => parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private async Task<JsonDocument> PostAsync(JiraSearchRequest body, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            HttpResponseMessage response;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, SearchPath)
                {
                    Content = JsonContent.Create(body, options: WireJson),
                };
                request.Headers.Authorization = BasicAuth();
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception e) when (IsUnreachable(e, cancellationToken))
            {
                if (attempt < MaxRetries)
                {
                    await delay.WaitAsync(Backoff(attempt), cancellationToken).ConfigureAwait(false);
                    continue;
                }

                throw new JiraReadException("Jira could not be reached");
            }

            using (response)
            {
                var status = (int)response.StatusCode;
                if (response.IsSuccessStatusCode)
                {
                    try
                    {
                        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                        await using (stream.ConfigureAwait(false))
                        {
                            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
                        }
                    }
                    catch (JsonException)
                    {
                        throw new JiraReadException("Jira's answer was not JSON");
                    }
                }

                if (status is 429 or 502 or 503 or 504 && attempt < MaxRetries)
                {
                    await delay.WaitAsync(Wait(response, attempt), cancellationToken).ConfigureAwait(false);
                    continue;
                }

                throw new JiraReadException(KindOf(status), status);
            }
        }
    }

    private AuthenticationHeaderValue BasicAuth()
    {
        var jira = jiraOptions.Value;
        return new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{jira.Email}:{jira.Token}")));
    }

    private static bool IsUnreachable(Exception e, CancellationToken cancellationToken)
        => e is HttpRequestException || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested);

    private static string KindOf(int status) => status switch
    {
        401 => "not signed in (check the service account's token)",
        403 => "not allowed to read these projects",
        400 => "Jira rejected the search (check Jira:Projects and Jira:StageField)",
        429 => "rate limited",
        _ => "Jira answered with an error",
    };

    // As long as Jira's Retry-After says, capped; without one, 1, 2, 4 seconds.
    private static TimeSpan Wait(HttpResponseMessage response, int attempt)
    {
        if (response.Headers.RetryAfter?.Delta is { } asked)
        {
            return asked < TimeSpan.Zero ? TimeSpan.Zero : asked > MaxWait ? MaxWait : asked;
        }

        return Backoff(attempt);
    }

    private static TimeSpan Backoff(int attempt)
    {
        var seconds = TimeSpan.FromSeconds(Math.Pow(2, attempt));
        return seconds > MaxWait ? MaxWait : seconds;
    }
}
