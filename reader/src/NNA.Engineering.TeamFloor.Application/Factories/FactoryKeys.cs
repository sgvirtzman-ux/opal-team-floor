using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application.Common.Exceptions;
using NNA.Engineering.TeamFloor.Application.Common.Interfaces;
using NNA.Engineering.TeamFloor.Application.Common.Options;
using NNA.Engineering.TeamFloor.Application.Common.Security;

namespace NNA.Engineering.TeamFloor.Application.Factories;

/// <summary>What checking a factory's key came to.</summary>
public enum KeyCheck
{
    /// <summary>The key is this factory's.</summary>
    Accepted,

    /// <summary>No such factory, a wrong key or a revoked one: all one answer, so a caller can't tell which.</summary>
    Refused,

    /// <summary>The keys have never been read, so nobody can be let in or turned away.</summary>
    Unavailable,
}

/// <summary>
/// Checks a factory's key for <c>POST /heartbeat</c>. Each factory has its own, so one can be revoked
/// alone. The keys are read from their source at most once every <c>Factories:KeyRefreshSeconds</c>,
/// however many calls come in, so a flood of bad calls costs the source nothing.
/// </summary>
public sealed partial class FactoryKeys(
    IFactoryKeySource source,
    IOptions<FactoryOptions> options,
    TimeProvider time,
    ILogger<FactoryKeys> logger) : IDisposable
{
    /// <summary>How soon a failed read is tried again, when that is sooner than the refresh.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    // Compared against when the factory is unknown, so that answer takes as long as a wrong key's.
    private const string NoSuchKey = "no-such-factory-no-such-key";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyDictionary<string, string>? _keys;
    private DateTimeOffset _readAgainAt = DateTimeOffset.MinValue;

    public async Task<KeyCheck> CheckAsync(string factory, string? given, CancellationToken cancellationToken)
    {
        var keys = await CurrentAsync(cancellationToken).ConfigureAwait(false);
        if (keys is null)
        {
            return KeyCheck.Unavailable;
        }

        var known = keys.TryGetValue(factory, out var expected);
        var matches = ApiKey.Matches(given, known ? expected! : NoSuchKey);
        return known && matches ? KeyCheck.Accepted : KeyCheck.Refused;
    }

    public void Dispose() => _gate.Dispose();

    private async Task<IReadOnlyDictionary<string, string>?> CurrentAsync(CancellationToken cancellationToken)
    {
        if (time.GetUtcNow() < _readAgainAt)
        {
            return _keys;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = time.GetUtcNow();
            if (now < _readAgainAt)
            {
                return _keys;
            }

            var refresh = TimeSpan.FromSeconds(options.Value.KeyRefreshSeconds);
            try
            {
                _keys = await source.LoadAsync(cancellationToken).ConfigureAwait(false);
                _readAgainAt = now + refresh;
            }
            catch (FactoryKeysException e)
            {
                // The keys read last time stand: a vault that is briefly away must not turn every factory offline.
                LogReadFailed(e.Message, _keys is null ? "no factory can send a heartbeat until they are" : "the ones read last stand");
                _readAgainAt = now + (refresh < RetryAfter ? refresh : RetryAfter);
            }

            return _keys;
        }
        finally
        {
            _gate.Release();
        }
    }

    [LoggerMessage(EventId = 1301, Level = LogLevel.Warning, Message = "Factory keys not read: {Failure}; {Consequence}")]
    private partial void LogReadFailed(string failure, string consequence);
}
