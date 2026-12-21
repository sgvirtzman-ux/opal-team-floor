using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application;
using NNA.Engineering.TeamFloor.Application.Abstractions;
using NNA.Engineering.TeamFloor.Infrastructure.Jira;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace NNA.Engineering.TeamFloor.Infrastructure.Tests;

public sealed class JiraTests : IDisposable
{
    private const string Token = "SENTINEL-JIRA-TOKEN";
    private const string TicketText = "SENTINEL-TICKET-TEXT";

    private readonly WireMockServer _jira = WireMockServer.Start();
    private readonly List<JsonObject> _issues = [];
    private readonly CapturingLoggerProvider _logs = new();

    public void Dispose() => _jira.Stop();

    private ITicketSource Source(Dictionary<string, string?>? overrides = null, string? site = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Jira:Site"] = site ?? _jira.Url,
            ["Jira:Email"] = "reader@example.com",
            ["Jira:ApiToken"] = Token,
            ["Jira:Projects"] = "PROJ, OPS",
            ["Jira:StageField"] = "Factory stage",
            ["SnapshotStore:Kind"] = "File",
            ["SnapshotStore:FilePath"] = Path.Combine(Path.GetTempPath(), "unused.json"),
        };
        foreach (var (k, v) in overrides ?? [])
        {
            settings[k] = v;
        }
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
            .AddLogging(b => b.AddProvider(_logs).SetMinimumLevel(LogLevel.Trace))
            .AddApplication()
            .AddInfrastructure(isDevelopment: true);
        services.PostConfigure<JiraOptions>(o => o.RetryBaseDelay = TimeSpan.Zero);
        return services.BuildServiceProvider().GetRequiredService<ITicketSource>();
    }

    private void Add(string key, string factory = "sam", string? job = null) => _issues.Add(new JsonObject
    {
        ["key"] = key,
        ["fields"] = new JsonObject
        {
            ["summary"] = $"Summary of {key}",
            ["status"] = new JsonObject { ["name"] = "In Progress" },
            // A real Jira wouldn't send these unasked; they're here to prove they're never read.
            ["description"] = $"{TicketText} description",
            ["comment"] = new JsonObject { ["comments"] = new JsonArray(new JsonObject { ["body"] = $"{TicketText} comment" }) },
        },
        ["properties"] = new JsonObject
        {
            ["opal.factory.job"] = new JsonObject { ["format"] = 1, ["factory"] = factory, ["job"] = job ?? $"{key.ToLowerInvariant()}-job", ["stage"] = "build" },
            ["some.other.property"] = new JsonObject { ["secret"] = TicketText },
        },
    });

    /// <summary>Jira's search: pages through the issues by nextPageToken, after any failures queued in <paramref name="failFirst"/>.</summary>
    private void Serve(int pageSize = 100, params (int Status, string? RetryAfter)[] failFirst)
    {
        var failures = new Queue<(int, string?)>(failFirst);
        _jira.Given(Request.Create().WithPath("/rest/api/3/search/jql").UsingPost()).RespondWith(Response.Create().WithCallback(request =>
        {
            if (failures.TryDequeue(out var failure))
            {
                var headers = new Dictionary<string, WireMock.Types.WireMockList<string>>();
                if (failure.Item2 is { } after)
                {
                    headers["Retry-After"] = new WireMock.Types.WireMockList<string>(after);
                }
                return new WireMock.ResponseMessage
                {
                    StatusCode = failure.Item1,
                    Headers = headers,
                    BodyData = new WireMock.Util.BodyData { DetectedBodyType = WireMock.Types.BodyType.String, BodyAsString = $"{{\"errorMessages\":[\"{TicketText} {Token}\"]}}" },
                };
            }
            var body = JsonNode.Parse(request.Body!)!;
            var start = body["nextPageToken"] is { } t ? int.Parse((string)t!, System.Globalization.CultureInfo.InvariantCulture) : 0;
            var chunk = _issues.Skip(start).Take(pageSize).Select(i => i.DeepClone()).ToArray();
            var last = start + pageSize >= _issues.Count;
            var page = new JsonObject { ["issues"] = new JsonArray(chunk), ["isLast"] = last };
            if (!last)
            {
                page["nextPageToken"] = (start + pageSize).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            return new WireMock.ResponseMessage
            {
                StatusCode = 200,
                BodyData = new WireMock.Util.BodyData { DetectedBodyType = WireMock.Types.BodyType.String, BodyAsString = page.ToJsonString() },
            };
        }));
    }

    private void ServeRaw(int status, string body) => _jira.Given(Request.Create().WithPath("/rest/api/3/search/jql").UsingPost())
        .RespondWith(Response.Create().WithStatusCode(status).WithBody(body));

    private JsonNode[] Requests => _jira.LogEntries.Select(e => JsonNode.Parse(e.RequestMessage!.Body!)!).ToArray();

    [Fact]
    public async Task It_asks_for_two_fields_and_one_property_and_reads_the_tickets()
    {
        Add("PROJ-1");
        Add("OPS-9", factory: "alex");
        Serve();
        var tickets = await Source().SearchAsync(TestContext.Current.CancellationToken);
        tickets.Select(t => (t.Key, t.Summary, t.Status)).ShouldBe([("PROJ-1", "Summary of PROJ-1", "In Progress"), ("OPS-9", "Summary of OPS-9", "In Progress")]);
        tickets[0].Property!.Value.GetProperty("factory").GetString().ShouldBe("sam");

        var request = Requests.Single();
        request["fields"]!.ToJsonString().ShouldBe("[\"summary\",\"status\"]");
        request["properties"]!.ToJsonString().ShouldBe("[\"opal.factory.job\"]");
        ((int)request["maxResults"]!).ShouldBe(100);
        ((string)request["jql"]!).ShouldBe("project in (PROJ, OPS) AND \"Factory stage\" is not EMPTY AND (statusCategory != Done OR updated >= -7d) ORDER BY key ASC");
        var auth = _jira.LogEntries.Single().RequestMessage!.Headers!["Authorization"].Single();
        auth.ShouldBe("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"reader@example.com:{Token}")));
    }

    [Fact]
    public async Task Nothing_but_the_four_things_is_kept_from_an_issue()
    {
        Add("PROJ-1");
        Serve();
        var ticket = (await Source().SearchAsync(TestContext.Current.CancellationToken)).Single();
        ticket.ToString().ShouldNotContain(TicketText);
        ticket.Property!.Value.GetRawText().ShouldNotContain(TicketText);
    }

    [Fact]
    public async Task Every_page_is_read()
    {
        for (var n = 1; n <= 250; n++)
        {
            Add($"PROJ-{n}");
        }
        Serve();
        (await Source().SearchAsync(TestContext.Current.CancellationToken)).Count.ShouldBe(250);
        Requests.Select(r => (string?)r["nextPageToken"]).ShouldBe([null, "100", "200"]);
    }

    [Fact]
    public async Task More_than_50_pages_is_refused()
    {
        for (var n = 1; n <= 52; n++)
        {
            Add($"PROJ-{n}");
        }
        Serve(pageSize: 1);
        (await Should.ThrowAsync<TicketSourceUnavailableException>(() => Source().SearchAsync(TestContext.Current.CancellationToken)))
            .Kind.ShouldBe("the search matched more tickets than the reader will read");
    }

    [Fact]
    public async Task Rate_limits_and_gateway_errors_are_retried()
    {
        Add("PROJ-1");
        Serve(failFirst: [(429, "0"), (503, null), (502, "0")]);
        (await Source().SearchAsync(TestContext.Current.CancellationToken)).Count.ShouldBe(1);
        _jira.LogEntries.Count().ShouldBe(4);
    }

    [Theory]
    [InlineData(429, "rate limited")]
    [InlineData(503, "Jira answered with an error")]
    public async Task After_three_retries_it_gives_up_with_a_plain_kind(int status, string kind)
    {
        Serve(failFirst: [(status, "0"), (status, "0"), (status, "0"), (status, "0")]);
        var error = await Should.ThrowAsync<TicketSourceUnavailableException>(() => Source().SearchAsync(TestContext.Current.CancellationToken));
        (error.Kind, error.Status).ShouldBe((kind, status));
        _jira.LogEntries.Count().ShouldBe(4);
    }

    [Theory]
    [InlineData(401, "not signed in (check the service account's token)")]
    [InlineData(403, "not allowed to read these projects")]
    [InlineData(400, "Jira rejected the search (check Jira:Projects and Jira:StageField)")]
    [InlineData(500, "Jira answered with an error")]
    public async Task Other_failures_arent_retried(int status, string kind)
    {
        Serve(failFirst: [(status, null)]);
        (await Should.ThrowAsync<TicketSourceUnavailableException>(() => Source().SearchAsync(TestContext.Current.CancellationToken))).Kind.ShouldBe(kind);
        _jira.LogEntries.Count().ShouldBe(1);
    }

    [Fact]
    public async Task A_site_that_doesnt_answer_says_so()
    {
        using var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop(); // nothing listens there now
        (await Should.ThrowAsync<TicketSourceUnavailableException>(() => Source(site: $"http://127.0.0.1:{port}").SearchAsync(TestContext.Current.CancellationToken)))
            .Kind.ShouldBe("Jira could not be reached");
    }

    [Theory]
    [InlineData("<html>maintenance</html>", "Jira's answer was not JSON")]
    [InlineData("[1,2]", "Jira's answer had an unexpected shape")]
    [InlineData("{\"issues\": \"none\"}", "Jira's answer had an unexpected shape")]
    public async Task An_answer_that_isnt_a_search_result_says_so(string body, string kind)
    {
        ServeRaw(200, body);
        (await Should.ThrowAsync<TicketSourceUnavailableException>(() => Source().SearchAsync(TestContext.Current.CancellationToken))).Kind.ShouldBe(kind);
    }

    [Fact]
    public async Task The_token_and_jiras_error_text_reach_no_exception_and_no_log()
    {
        var seen = new StringBuilder();
        foreach (var status in new[] { 400, 401, 403, 429, 500, 503 })
        {
            _jira.Reset();
            _jira.ResetLogEntries();
            Serve(failFirst: [(status, "0"), (status, "0"), (status, "0"), (status, "0")]);
            var error = await Should.ThrowAsync<TicketSourceUnavailableException>(() => Source().SearchAsync(TestContext.Current.CancellationToken));
            seen.Append(error).Append(error.Message).Append(error.InnerException);
        }
        seen.Append(string.Join('\n', _logs.Lines));
        foreach (var secret in new[] { Token, TicketText, "Basic ", Convert.ToBase64String(Encoding.UTF8.GetBytes($"reader@example.com:{Token}")) })
        {
            seen.ToString().ShouldNotContain(secret);
        }
    }

    [Fact]
    public void Retry_after_is_honoured_and_capped_at_30_seconds_and_otherwise_doubles()
    {
        static HttpResponseMessage After(string value)
        {
            var r = new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests);
            r.Headers.TryAddWithoutValidation("Retry-After", value);
            return r;
        }
        var one = TimeSpan.FromSeconds(1);
        JiraRetry.DelayFor(After("7"), 0, one).ShouldBe(TimeSpan.FromSeconds(7));
        JiraRetry.DelayFor(After("86400"), 0, one).ShouldBe(TimeSpan.FromSeconds(30));
        JiraRetry.DelayFor(null, 0, one).ShouldBe(one);
        JiraRetry.DelayFor(null, 1, one).ShouldBe(TimeSpan.FromSeconds(2));
        JiraRetry.DelayFor(null, 2, one).ShouldBe(TimeSpan.FromSeconds(4));
        JiraRetry.DelayFor(null, 9, one).ShouldBe(TimeSpan.FromSeconds(30));
    }

    [Theory]
    [InlineData("Jira:Site", "team.atlassian.net")]
    [InlineData("Jira:Site", "https://team.atlassian.net/jira")]
    [InlineData("Jira:Site", "http://team.atlassian.net")]
    [InlineData("Jira:Email", "")]
    [InlineData("Jira:ApiToken", "")]
    [InlineData("Jira:Projects", "")]
    [InlineData("Jira:Projects", "PROJ) OR project is not EMPTY --")]
    [InlineData("Jira:Projects", "proj")]
    [InlineData("Jira:StageField", "x\" OR \"y")]
    [InlineData("Jira:StageField", "cf[10042] OR 1=1")]
    [InlineData("Jira:PropertyKey", "a b")]
    public void Bad_settings_are_refused_by_name_and_never_echo_a_value(string key, string value)
    {
        var error = Should.Throw<OptionsValidationException>(() => Source(new() { [key] = value }).Site);
        error.Message.ShouldContain(key);
        error.Message.ShouldNotContain(Token);
        if (value.Length > 4)
        {
            error.Message.ShouldNotContain(value);
        }
    }

    [Fact]
    public void A_stage_field_given_by_id_is_used_bare_and_projects_trim()
    {
        var jql = JqlBuilder.Build(new JiraOptions { Projects = " PROJ ,OPS,", StageField = "cf[10042]" }, 3);
        jql.ShouldBe("project in (PROJ, OPS) AND cf[10042] is not EMPTY AND (statusCategory != Done OR updated >= -3d) ORDER BY key ASC");
    }
}
