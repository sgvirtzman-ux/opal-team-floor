using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using NNA.Engineering.TeamFloor.Application;
using NNA.Engineering.TeamFloor.Application.Features.RebuildSnapshot;
using NNA.Engineering.TeamFloor.Infrastructure;
using NNA.Engineering.TeamFloor.Reader.Security;
using NNA.Engineering.TeamFloor.Reader.Ticking;
using Wolverine;
using Wolverine.Http;

namespace NNA.Engineering.TeamFloor.Reader;

/// <summary>The composition root: every layer wired up, and the pipeline.</summary>
public static class ReaderHost
{
    /// <summary>Requests bigger than this are refused: no endpoint reads a body.</summary>
    public const long MaxRequestBytes = 1024;

    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = MaxRequestBytes);

        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(builder.Environment.IsDevelopment());
        builder.Services.AddOptions<DoorbellOptions>().BindConfiguration(DoorbellOptions.Section).ValidateDataAnnotations().ValidateOnStart();

        builder.Services.AddAuthentication(DoorbellKeyHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, DoorbellKeyHandler>(DoorbellKeyHandler.SchemeName, null);
        builder.Services.AddAuthorization();

        builder.Host.UseWolverine(WolverineSetup.Configure);
        builder.Services.AddWolverineHttp();

        builder.Services.AddSingleton<IRebuildRequester, BusRebuildRequester>();
        builder.Services.AddHostedService<RebuildTicker>();

        if (!string.IsNullOrEmpty(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
        {
            builder.Services.AddOpenTelemetry()
                .UseAzureMonitor()
                .WithTracing(t => t.AddSource("Wolverine"))
                .WithMetrics(m => m.AddMeter("Wolverine", RebuildEventsHandler.MeterName));
        }

        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            if (context.Request.ContentLength > MaxRequestBytes)
            {
                context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                return;
            }
            await next(context);
        });
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapWolverineEndpoints();
        return app;
    }
}
