using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application;
using NNA.Engineering.TeamFloor.Application.Features.RebuildSnapshot;
using Wolverine;
using Wolverine.Http;

namespace NNA.Engineering.TeamFloor.Reader.Features.Doorbell;

/// <summary>
/// <c>POST /doorbell</c>: Jira Automation rings it when a ticket's Factory stage changes. Answers 202 at once
/// and asks for a rebuild after the settle delay, so the factory's writes can land first. The body is ignored.
/// </summary>
public static class RingDoorbellEndpoint
{
    [WolverinePost("/doorbell")]
    [Authorize]
    public static (IResult, OutgoingMessages) Post(TimeProvider clock, IOptions<ReaderOptions> options)
    {
        var rebuild = new RebuildSnapshot(clock.GetUtcNow(), RebuildReason.Doorbell);
        var outgoing = new OutgoingMessages();
        if (options.Value.SettleSeconds > 0)
        {
            outgoing.Delay(rebuild, TimeSpan.FromSeconds(options.Value.SettleSeconds));
        }
        else
        {
            outgoing.Add(rebuild);
        }
        return (Results.Accepted(), outgoing);
    }
}
