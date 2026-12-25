using Azure.Monitor.OpenTelemetry.AspNetCore;
using JasperFx.CodeGeneration;
using NNA.Engineering.TeamFloor.Api.Common;
using NNA.Engineering.TeamFloor.Application;
using NNA.Engineering.TeamFloor.Application.Common.Endpoints;
using NNA.Engineering.TeamFloor.Infrastructure;
using Wolverine;

// `dotnet run -- --once [--out <file>]` rebuilds the snapshot once and exits: for laptops, no Azure needed.
if (args.Contains(RunOnce.Switch))
{
    return await RunOnce.RunAsync(args).ConfigureAwait(false);
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureApplication().AddRebuildJob();
builder.Services.ConfigureInfrastructure(builder.Configuration).AddDoorbellOptions(builder.Configuration).AddFactoryKeys(builder.Configuration);
builder.Services.AddHealthChecks();
builder.Services.AddProblemDetails();

// Logs, traces and metrics to Application Insights when its connection string is set (in Azure).
if (!string.IsNullOrWhiteSpace(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
{
    builder.Services.AddOpenTelemetry().UseAzureMonitor();
}

builder.Host.UseWolverine(options =>
{
    options.ApplicationAssembly = typeof(Program).Assembly;
    options.ConfigureMessaging();

    // Compile the message handlers' glue code at startup, so nothing has to be pre-generated.
    options.CodeGeneration.TypeLoadMode = TypeLoadMode.Dynamic;
});

var app = builder.Build();

app.UseExceptionHandler();
app.MapGet("/app-info", () => AppInfo.Current).ExcludeFromDescription();
app.MapHealthChecks("/health");
app.MapEndpoints();

await app.RunAsync().ConfigureAwait(false);
return 0;

/// <summary>The entry point, visible to the tests' <c>WebApplicationFactory</c>.</summary>
public partial class Program;
