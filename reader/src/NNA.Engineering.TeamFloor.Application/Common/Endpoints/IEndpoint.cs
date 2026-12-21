using Microsoft.AspNetCore.Routing;

namespace NNA.Engineering.TeamFloor.Application.Common.Endpoints;

/// <summary>A minimal-API endpoint, found and mapped at startup by <see cref="EndpointExtensions"/>.</summary>
public interface IEndpoint
{
    void MapEndpoint(IEndpointRouteBuilder app);
}
