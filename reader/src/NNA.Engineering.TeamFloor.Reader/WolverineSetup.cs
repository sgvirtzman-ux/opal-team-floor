using JasperFx.CodeGeneration;
using NNA.Engineering.TeamFloor.Application.Features.RebuildSnapshot;
using Wolverine;
using Wolverine.ErrorHandling;

namespace NNA.Engineering.TeamFloor.Reader;

internal static class WolverineSetup
{
    public const string RebuildQueue = "rebuild";

    public static void Configure(WolverineOptions opts)
    {
        // The handlers are plain classes in the Application assembly.
        opts.ApplicationAssembly = typeof(WolverineSetup).Assembly;
        opts.Discovery.IncludeAssembly(typeof(RebuildSnapshot).Assembly);

        // Wolverine's glue code for handlers and endpoints is generated ahead of time and committed
        // (Internal/Generated, by `dotnet run -- codegen write`), so nothing is compiled at runtime: no
        // compiler on App Service, a faster cold start, and the tests run exactly the code that ships.
        // CI fails when the committed code is out of date.
        opts.CodeGeneration.TypeLoadMode = TypeLoadMode.Static;

        // One rebuild at a time, in order: that is what stops rebuilds overlapping. In memory on purpose:
        // a lost request costs nothing, the next tick catches up, so there is no message store.
        opts.LocalQueue(RebuildQueue).Sequential().BufferedInMemory();
        opts.PublishMessage<RebuildSnapshot>().ToLocalQueue(RebuildQueue);

        // The handler deals with the ticket source failing. Anything else is logged and the message dropped:
        // the next tick is the retry, so no retries and no dead-letter queue here.
        opts.OnException<Exception>().Discard();
    }
}
