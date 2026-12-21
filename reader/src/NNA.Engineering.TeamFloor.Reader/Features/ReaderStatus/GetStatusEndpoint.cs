using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using NNA.Engineering.TeamFloor.Application.Features.ReaderStatus;
using Wolverine;
using Wolverine.Http;

namespace NNA.Engineering.TeamFloor.Reader.Features.ReaderStatus;

/// <summary>What <c>/status</c> answers: the reader's state and this app's version.</summary>
public sealed record StatusResponse(string Version, ReaderStatusView Reader);

/// <summary><c>GET /status</c>, with the doorbell key: how is the reader doing? Asks the GetReaderStatus query.</summary>
public static class GetStatusEndpoint
{
    private static readonly string Version =
        typeof(GetStatusEndpoint).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    [WolverineGet("/status")]
    [Authorize]
    public static async Task<StatusResponse> Get(IMessageBus bus) =>
        new(Version, await bus.InvokeAsync<ReaderStatusView>(new GetReaderStatus()));
}
