using NNA.Engineering.TeamFloor.Domain.Tickets;

namespace NNA.Engineering.TeamFloor.Application.Abstractions;

/// <summary>Where the tickets come from (Jira, in production).</summary>
public interface ITicketSource
{
    /// <summary>The site tickets link to, with no trailing slash: <c>{Site}/browse/{key}</c>.</summary>
    string Site { get; }

    /// <summary>Every ticket a factory has reported on, less those finished long ago.</summary>
    /// <exception cref="TicketSourceUnavailableException">The tickets couldn't be read.</exception>
    Task<IReadOnlyList<TicketRecord>> SearchAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The tickets couldn't be read. <see cref="Kind"/> is plain words, safe to show on the floor: it never
/// holds a secret, a request, a response body or ticket text.
/// </summary>
public sealed class TicketSourceUnavailableException(string kind, int? status = null)
    : Exception($"ticket source: {kind}" + (status is { } s ? $" (HTTP {s})" : ""))
{
    public string Kind { get; } = kind;

    public int? Status { get; } = status;
}
