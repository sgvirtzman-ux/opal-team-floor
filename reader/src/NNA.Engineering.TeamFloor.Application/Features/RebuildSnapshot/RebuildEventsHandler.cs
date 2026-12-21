using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;

namespace NNA.Engineering.TeamFloor.Application.Features.RebuildSnapshot;

/// <summary>Logs each rebuild in one line and counts it by outcome. The first subscriber to the rebuild events.</summary>
public sealed partial class RebuildEventsHandler(ILogger<RebuildEventsHandler> logger)
{
    public const string MeterName = "NNA.Engineering.TeamFloor.Reader";

    private static readonly Meter Meter = new(MeterName);
    private static readonly Counter<long> Rebuilds = Meter.CreateCounter<long>("teamfloor.rebuilds", description: "Rebuilds, by outcome");

    public void Handle(SnapshotWritten e)
    {
        Count(e);
        LogWritten(logger, e.Request.Reason, e.Jobs, e.Factories, e.Skipped.UnknownFormat, e.Skipped.NoProperty, e.Skipped.Invalid);
    }

    public void Handle(SnapshotUnchanged e)
    {
        Count(e);
        LogUnchanged(logger, e.Request.Reason, e.Conflict);
    }

    public void Handle(RebuildSkipped e)
    {
        Count(e);
        LogSkipped(logger, e.Request.Reason);
    }

    public void Handle(TicketSourceFailed e)
    {
        Count(e);
        LogFailed(logger, e.Request.Reason, e.Kind, e.Since);
    }

    private static void Count(RebuildFinished e) => Rebuilds.Add(1, new KeyValuePair<string, object?>("outcome", e.Outcome.ToString()));

    [LoggerMessage(Level = LogLevel.Information, Message = "Rebuild ({Reason}): written, {Jobs} jobs from {Factories} factories; skipped {UnknownFormat} unknown format, {NoProperty} no property, {Invalid} invalid")]
    private static partial void LogWritten(ILogger logger, RebuildReason reason, int jobs, int factories, int unknownFormat, int noProperty, int invalid);

    [LoggerMessage(Level = LogLevel.Information, Message = "Rebuild ({Reason}): unchanged (conflict: {Conflict})")]
    private static partial void LogUnchanged(ILogger logger, RebuildReason reason, bool conflict);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Rebuild ({Reason}): skipped, a later read covered it")]
    private static partial void LogSkipped(ILogger logger, RebuildReason reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rebuild ({Reason}): the tickets couldn't be read ({Kind}), failing since {Since}; the last snapshot stands")]
    private static partial void LogFailed(ILogger logger, RebuildReason reason, string kind, DateTimeOffset since);
}
