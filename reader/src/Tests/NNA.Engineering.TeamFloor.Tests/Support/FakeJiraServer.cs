using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace NNA.Engineering.TeamFloor.Tests.Support;

/// <summary><see cref="FakeJira"/> on a real port on 127.0.0.1, for tests that run the reader end to end.</summary>
internal sealed class FakeJiraServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    private FakeJiraServer(WebApplication app, FakeJira jira, string site)
    {
        _app = app;
        Jira = jira;
        Site = site;
    }

    public FakeJira Jira { get; }

    public string Site { get; }

    public static async Task<FakeJiraServer> StartAsync(FakeJira jira)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.Run(async context =>
        {
            using var reader = new StreamReader(context.Request.Body);
            var body = await reader.ReadToEndAsync();
            var (status, headers, json) = jira.Answer(context.Request.Path, context.Request.Headers.Authorization, body);
            context.Response.StatusCode = status;
            foreach (var (name, value) in headers)
            {
                context.Response.Headers[name] = value;
            }

            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(json);
        });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new FakeJiraServer(app, jira, address.TrimEnd('/'));
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
