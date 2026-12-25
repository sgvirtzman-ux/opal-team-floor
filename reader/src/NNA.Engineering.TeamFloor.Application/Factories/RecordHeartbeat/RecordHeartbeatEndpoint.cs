using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using NNA.Engineering.TeamFloor.Application.Common.Endpoints;
using NNA.Engineering.TeamFloor.Application.Common.Security;
using NNA.Engineering.TeamFloor.Application.Snapshots;
using Wolverine;

namespace NNA.Engineering.TeamFloor.Application.Factories.RecordHeartbeat;

/// <summary>
/// <c>POST /heartbeat</c>: a running factory's "still here", every minute or so, and its "stopping"
/// at a clean stop. The body is <c>{"factory": "…", "format": 1, "at": "…Z", "stopped": false}</c>;
/// the factory's own key goes in the <c>x-api-key</c> header. It answers 204, 400 for a body it
/// can't read, 401 for a key that isn't this factory's, and 503 while the keys can't be read.
/// </summary>
internal sealed partial class RecordHeartbeatEndpoint : IEndpoint
{
    /// <summary>A heartbeat is a few dozen bytes; anything past this isn't one.</summary>
    public const int BodyLimit = 2048;

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("heartbeat", BeatAsync)
            .WithTags("Factories")
            .WithSummary("Send a factory's heartbeat")
            .WithDescription("Says that a factory is running, or that it is stopping. Needs that factory's own key in the x-api-key header.");
    }

    internal static async Task<Results<NoContent, ProblemHttpResult, UnauthorizedHttpResult>> BeatAsync(
        HttpRequest request,
        FactoryKeys keys,
        IMessageBus bus,
        TimeProvider time,
        ILogger<RecordHeartbeatEndpoint> logger,
        CancellationToken cancellationToken)
    {
        var body = Read(await ReadBodyAsync(request, cancellationToken).ConfigureAwait(false));
        if (body.Factory is null)
        {
            return Problem(StatusCodes.Status400BadRequest, body.Problem ?? "factory must be the factory's name");
        }

        // The key before anything else the body says: only the factory itself is told what is wrong with the rest.
        switch (await keys.CheckAsync(body.Factory, request.Headers[ApiKey.Header], cancellationToken).ConfigureAwait(false))
        {
            case KeyCheck.Unavailable:
                return Problem(StatusCodes.Status503ServiceUnavailable, "the reader can't check keys right now; try again later");
            case KeyCheck.Refused:
                LogRefused(logger, body.Factory);
                return TypedResults.Unauthorized();
        }

        if (body.Problem is not null)
        {
            return Problem(StatusCodes.Status400BadRequest, body.Problem);
        }

        await bus.InvokeAsync(new RecordHeartbeat(body.Factory, body.Stopped, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// What a body says. <c>Factory</c> is null when the body names none; <c>Problem</c> says what else
    /// is wrong with it, in words that repeat nothing the caller sent.
    /// </summary>
    internal static (string? Factory, bool Stopped, string? Problem) Read(ReadOnlyMemory<byte>? body)
    {
        if (body is null)
        {
            return (null, false, $"the body must be JSON of at most {BodyLimit} bytes");
        }

        try
        {
            using var document = JsonDocument.Parse(body.Value);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, false, "the body must be a JSON object");
            }

            var factory = root.TryGetProperty("factory", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null;
            if (!FactoryName.IsValid(factory))
            {
                return (null, false, null);
            }

            if (!root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.Number || format.GetDouble() != RecordHeartbeat.Format)
            {
                return (factory, false, $"format must be {RecordHeartbeat.Format}: this reader takes no other");
            }

            // `at` is the factory's own clock. It is checked for shape and otherwise left alone: the reader's clock decides.
            if (root.TryGetProperty("at", out var at) && (at.ValueKind != JsonValueKind.String || SnapshotTime.Parse(at.GetString()) is null))
            {
                return (factory, false, "at must be a UTC time like 2026-12-20T18:00:00Z");
            }

            var stopped = false;
            if (root.TryGetProperty("stopped", out var flag))
            {
                if (flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    return (factory, false, "stopped must be true or false");
                }

                stopped = flag.GetBoolean();
            }

            return (factory, stopped, null);
        }
        catch (JsonException)
        {
            return (null, false, "the body must be JSON");
        }
    }

    // The whole body if it fits in BodyLimit, else null: a caller without a key can't make the reader hold more.
    private static async Task<ReadOnlyMemory<byte>?> ReadBodyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength > BodyLimit)
        {
            return null;
        }

        var buffer = new byte[BodyLimit + 1];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await request.Body.ReadAsync(buffer.AsMemory(length), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            length += read;
        }

        return length > BodyLimit ? null : buffer.AsMemory(0, length);
    }

    private static ProblemHttpResult Problem(int status, string detail)
        => TypedResults.Problem(detail: detail, statusCode: status);

    [LoggerMessage(EventId = 1201, Level = LogLevel.Information, Message = "Heartbeat refused for {Factory}: no such factory, or not its key")]
    private static partial void LogRefused(ILogger logger, string factory);
}
