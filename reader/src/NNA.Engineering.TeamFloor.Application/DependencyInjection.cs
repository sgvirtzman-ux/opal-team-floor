using Microsoft.Extensions.DependencyInjection;

namespace NNA.Engineering.TeamFloor.Application;

public static class DependencyInjection
{
    /// <summary>
    /// The Application's own settings. Its handlers need no registration: the host's message bus finds
    /// them by convention (any public class named *Handler with a Handle method).
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddOptions<ReaderOptions>()
            .BindConfiguration(ReaderOptions.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton(TimeProvider.System);
        return services;
    }
}
