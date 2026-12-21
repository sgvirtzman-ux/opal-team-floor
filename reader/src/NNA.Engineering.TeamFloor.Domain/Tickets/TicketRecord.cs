using System.Text.Json;

namespace NNA.Engineering.TeamFloor.Domain.Tickets;

/// <summary>
/// One Jira ticket, as the ticket source hands it over: the only four things the reader ever reads.
/// Nothing here is trusted yet; the allowlist decides what of it reaches a snapshot.
/// </summary>
/// <param name="Key">The ticket's key, as Jira sent it.</param>
/// <param name="Summary">The ticket's summary, if it was a string.</param>
/// <param name="Status">The status's name, if it was a string.</param>
/// <param name="Property">The factory's issue property, or null when the ticket has none. Must outlive its document (cloned).</param>
public sealed record TicketRecord(string? Key, string? Summary, string? Status, JsonElement? Property);
