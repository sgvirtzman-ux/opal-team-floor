using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace NNA.Engineering.TeamFloor.Tests.Support;

/// <summary>
/// A stand-in for Jira Cloud's JQL search: serves <c>POST /rest/api/3/search/jql</c> from a list of
/// issues, a page at a time, and records every request. <see cref="Fail"/> is a queue of answers to
/// give before it behaves again. Every issue it returns also carries a description and comments the
/// reader never asked for, so a test can prove they go nowhere. The port of <c>tests/fake_jira.py</c>.
/// </summary>
internal sealed class FakeJira(string email = "reader@example.com", string token = TestData.Token)
{
    public const string Sentinel = "SENTINEL-TICKET-TEXT";

    private readonly string _auth = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{email}:{token}"));
    private readonly Lock _gate = new();

    public List<JsonObject> Issues { get; } = [];

    /// <summary>Every search body received.</summary>
    public List<JsonObject> Requests { get; } = [];

    /// <summary>Answers to give before behaving, used up one per request.</summary>
    public Queue<(int Status, Dictionary<string, string> Headers)> Fail { get; } = new();

    public int PageSize { get; set; } = 100;

    /// <summary>When set, the site can't be reached at all.</summary>
    public bool Down { get; set; }

    public void Add(string key, string summary, JsonNode? property = null, string status = "In Progress", string propertyKey = "opal.factory.job")
    {
        var properties = new JsonObject();
        if (property is not null)
        {
            properties[propertyKey] = property;
        }

        Issues.Add(new JsonObject { ["key"] = key, ["summary"] = summary, ["status"] = status, ["properties"] = properties });
    }

    public void FailWith(int status, int times = 1, Dictionary<string, string>? headers = null)
    {
        for (var i = 0; i < times; i++)
        {
            Fail.Enqueue((status, headers ?? []));
        }
    }

    public (int Status, Dictionary<string, string> Headers, string Body) Answer(string path, string? authorization, string body)
    {
        lock (_gate)
        {
            if (path != "/rest/api/3/search/jql")
            {
                return (404, [], """{"errorMessages":["no such path"]}""");
            }

            var request = JsonNode.Parse(body)!.AsObject();
            Requests.Add(request);
            if (Fail.TryDequeue(out var failure))
            {
                return (failure.Status, failure.Headers, $$"""{"errorMessages":["{{Sentinel}} in an error body"]}""");
            }

            if (authorization != _auth)
            {
                return (401, [], """{"errorMessages":["bad credentials"]}""");
            }

            var start = int.TryParse((string?)request["nextPageToken"], out var token) ? token : 0;
            var size = Math.Min((int?)request["maxResults"] ?? 50, PageSize);
            var chunk = Issues.Skip(start).Take(size).ToList();
            var last = start + size >= Issues.Count;
            var answer = new JsonObject
            {
                ["issues"] = new JsonArray(chunk.Select(issue => (JsonNode)Shape(issue, request)).ToArray()),
                ["isLast"] = last,
            };
            if (!last)
            {
                answer["nextPageToken"] = (start + size).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return (200, [], answer.ToJsonString());
        }
    }

    private static JsonObject Shape(JsonObject issue, JsonObject request)
    {
        var fields = new JsonObject
        {
            ["summary"] = issue["summary"]?.DeepClone(),
            ["status"] = new JsonObject { ["name"] = issue["status"]?.DeepClone() },

            // Never asked for; a real Jira wouldn't send them. Sent here to prove they're not read.
            ["description"] = $"{Sentinel} description",
            ["comment"] = new JsonObject { ["comments"] = new JsonArray(new JsonObject { ["body"] = $"{Sentinel} comment" }) },
        };
        var properties = new JsonObject();
        var stored = issue["properties"]!.AsObject();
        foreach (var key in request["properties"]?.AsArray() ?? [])
        {
            var name = (string)key!;
            if (stored.TryGetPropertyValue(name, out var value))
            {
                properties[name] = value?.DeepClone();
            }
        }

        return new JsonObject { ["key"] = issue["key"]?.DeepClone(), ["fields"] = fields, ["properties"] = properties };
    }

    /// <summary>The fake as an <see cref="HttpMessageHandler"/>, for an in-process <see cref="HttpClient"/>.</summary>
    public HttpMessageHandler Handler() => new FakeJiraHandler(this);

    private sealed class FakeJiraHandler(FakeJira jira) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (jira.Down)
            {
                throw new HttpRequestException("connection refused");
            }

            var body = request.Content is null ? "{}" : await request.Content.ReadAsStringAsync(cancellationToken);
            var (status, headers, json) = jira.Answer(request.RequestUri!.AbsolutePath, request.Headers.Authorization?.ToString(), body);
            var response = new HttpResponseMessage((HttpStatusCode)status)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
                RequestMessage = request,
            };
            foreach (var (name, value) in headers)
            {
                response.Headers.TryAddWithoutValidation(name, value);
            }

            return response;
        }
    }
}
