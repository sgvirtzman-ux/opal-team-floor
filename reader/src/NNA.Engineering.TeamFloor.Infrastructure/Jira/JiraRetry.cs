using System.Net;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using Polly.Timeout;

namespace NNA.Engineering.TeamFloor.Infrastructure.Jira;

/// <summary>When to try Jira again, and how long to wait first.</summary>
internal static class JiraRetry
{
    public const int MaxRetries = 3;
    public static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Rate limits, gateway errors, timeouts and connection failures. Never anything else.</summary>
    public static bool ShouldRetry(Outcome<HttpResponseMessage> outcome) => outcome switch
    {
        { Exception: HttpRequestException or TimeoutRejectedException } => true,
        { Result.StatusCode: HttpStatusCode.TooManyRequests or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout } => true,
        _ => false,
    };

    /// <summary>As long as Jira's Retry-After says, capped at 30 s; otherwise 1 s, 2 s, 4 s (from <paramref name="baseDelay"/>).</summary>
    public static TimeSpan DelayFor(HttpResponseMessage? response, int attempt, TimeSpan baseDelay)
    {
        var asked = response?.Headers.RetryAfter switch
        {
            { Delta: { } delta } => delta,
            { Date: { } date } => date - DateTimeOffset.UtcNow,
            _ => (TimeSpan?)null,
        };
        var wait = asked ?? baseDelay * Math.Pow(2, attempt);
        return wait < TimeSpan.Zero ? TimeSpan.Zero : wait > MaxWait ? MaxWait : wait;
    }

    public static HttpRetryStrategyOptions Strategy(TimeSpan baseDelay) => new()
    {
        MaxRetryAttempts = MaxRetries,
        ShouldRetryAfterHeader = false, // DelayFor reads it, with a cap
        UseJitter = false,
        ShouldHandle = args => ValueTask.FromResult(ShouldRetry(args.Outcome)),
        DelayGenerator = args => ValueTask.FromResult<TimeSpan?>(DelayFor(args.Outcome.Result, args.AttemptNumber, baseDelay)),
    };
}
