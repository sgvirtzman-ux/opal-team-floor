using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Wolverine;

namespace NNA.Engineering.TeamFloor.Application.Common.Behaviours;

/// <summary>
/// Wolverine middleware for every handler: a warning when a message takes over
/// <see cref="ThresholdMilliseconds"/>. Fulfillment's <c>PerformanceBehaviour</c>, without MediatR.
/// </summary>
public static partial class SlowMessageMiddleware
{
    public const long ThresholdMilliseconds = 1000;

    public static Stopwatch Before() => Stopwatch.StartNew();

    public static void Finally(Stopwatch stopwatch, ILogger logger, Envelope envelope)
    {
        ArgumentNullException.ThrowIfNull(stopwatch);
        ArgumentNullException.ThrowIfNull(envelope);
        stopwatch.Stop();
        if (stopwatch.ElapsedMilliseconds > ThresholdMilliseconds)
        {
            LogSlow(logger, envelope.MessageType ?? "message", stopwatch.ElapsedMilliseconds);
        }
    }

    [LoggerMessage(EventId = 2050, Level = LogLevel.Warning, Message = "Long running message: {MessageType} ({ElapsedMilliseconds} milliseconds)")]
    private static partial void LogSlow(ILogger logger, string messageType, long elapsedMilliseconds);
}
