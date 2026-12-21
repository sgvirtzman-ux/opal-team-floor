using System.Text.Json;

namespace NNA.Engineering.TeamFloor.Application.Common.Models;

/// <summary>
/// One Jira ticket as the reader sees it: the only four things it reads from Jira. Each is
/// whatever Jira sent, unchecked; <see cref="Snapshots.SnapshotBuilder"/> decides what is kept.
/// </summary>
/// <param name="Key">The ticket key, or null when Jira sent something that isn't a string.</param>
/// <param name="Summary">The summary, or null.</param>
/// <param name="Status">The status's name, or null.</param>
/// <param name="Property">The <c>opal.factory.job</c> property's value, or null when the ticket has none.</param>
public sealed record FactoryTicket(string? Key, string? Summary, string? Status, JsonElement? Property);
