using Wolverine.Http;

namespace NNA.Engineering.TeamFloor.Reader.Features.Health;

/// <summary><c>GET /health</c>: liveness, for App Service's health check. Open, and says nothing.</summary>
public static class HealthEndpoint
{
    [WolverineGet("/health")]
    public static IResult Get() => Results.Ok();
}
