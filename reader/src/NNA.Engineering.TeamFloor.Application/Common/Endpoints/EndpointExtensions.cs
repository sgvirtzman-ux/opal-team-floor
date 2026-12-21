using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace NNA.Engineering.TeamFloor.Application.Common.Endpoints;

public static class EndpointExtensions
{
    /// <summary>Registers every <see cref="IEndpoint"/> in this assembly.</summary>
    public static IServiceCollection AddEndpoints(this IServiceCollection services)
        => services.AddEndpoints(Assembly.GetExecutingAssembly());

    public static IServiceCollection AddEndpoints(this IServiceCollection services, Assembly assembly)
    {
        var descriptors = assembly
            .DefinedTypes
            .Where(type => type is { IsAbstract: false, IsInterface: false } && type.IsAssignableTo(typeof(IEndpoint)))
            .Select(type => ServiceDescriptor.Transient(typeof(IEndpoint), type))
            .ToArray();

        services.TryAddEnumerable(descriptors);
        return services;
    }

    /// <summary>Maps every registered <see cref="IEndpoint"/>.</summary>
    public static IEndpointRouteBuilder MapEndpoints(this WebApplication app)
    {
        foreach (var endpoint in app.Services.GetRequiredService<IEnumerable<IEndpoint>>())
        {
            endpoint.MapEndpoint(app);
        }

        return app;
    }
}
