using NNA.Engineering.TeamFloor.Application.Common.Exceptions;
using NNA.Engineering.TeamFloor.Application.Common.Models;

namespace NNA.Engineering.TeamFloor.Application.Common.Interfaces;

/// <summary>Read-only Jira: the one search the reader makes.</summary>
public interface IJiraClient
{
    /// <summary>The Jira site tickets link to, like <c>https://team.atlassian.net</c>.</summary>
    string Site { get; }

    /// <summary>Every ticket a factory has reported on, less the ones finished long ago.</summary>
    /// <exception cref="JiraReadException">Jira could not be read.</exception>
    Task<IReadOnlyList<FactoryTicket>> SearchAsync(CancellationToken cancellationToken);
}
