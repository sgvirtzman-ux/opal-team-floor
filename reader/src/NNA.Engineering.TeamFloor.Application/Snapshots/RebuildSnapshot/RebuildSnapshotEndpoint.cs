using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application.Common.Endpoints;
using NNA.Engineering.TeamFloor.Application.Common.Options;
using NNA.Engineering.TeamFloor.Application.Common.Security;
using Wolverine;

namespace NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot;

/// <summary>
/// <c>POST /doorbell</c>: Jira Automation's "a factory ticket changed". It checks the key, schedules a
/// rebuild <c>Doorbell:DelaySeconds</c> ahead, and answers 202. No other work: the rebuild runs
/// on the reader's queue, so a burst of rings makes one rebuild.
/// </summary>
internal sealed class RebuildSnapshotEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("doorbell", RingAsync)
            .WithTags("Snapshots")
            .WithSummary("Ring the doorbell")
            .WithDescription("Asks for a rebuild of the team snapshot soon. Needs the doorbell key in the x-api-key header.");
    }

    internal static async Task<Results<Accepted, UnauthorizedHttpResult>> RingAsync(
        HttpRequest request,
        IMessageBus bus,
        IOptions<DoorbellOptions> options,
        TimeProvider time)
    {
        if (!ApiKey.Matches(request.Headers[ApiKey.Header], options.Value.Key))
        {
            return TypedResults.Unauthorized();
        }

        var message = new RebuildSnapshot(time.GetUtcNow(), RebuildTrigger.Doorbell);
        var delay = TimeSpan.FromSeconds(options.Value.DelaySeconds);
        if (delay > TimeSpan.Zero)
        {
            await bus.ScheduleAsync(message, delay).ConfigureAwait(false);
        }
        else
        {
            await bus.PublishAsync(message).ConfigureAwait(false);
        }

        return TypedResults.Accepted((string?)null);
    }
}
