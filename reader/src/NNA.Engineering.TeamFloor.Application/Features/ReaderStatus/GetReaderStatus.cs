using NNA.Engineering.TeamFloor.Application.Abstractions;

namespace NNA.Engineering.TeamFloor.Application.Features.ReaderStatus;

/// <summary>The query: how is the reader doing? Reads the ledger and changes nothing.</summary>
public sealed record GetReaderStatus;

/// <summary>What <c>/status</c> shows. No secrets and no ticket text.</summary>
public sealed record ReaderStatusView(
    string? LastOutcome,
    DateTimeOffset? LastOutcomeAt,
    DateTimeOffset? LastWrittenAt,
    string? ErrorKind,
    DateTimeOffset? ErrorSince,
    int? Jobs,
    int? Factories);

public static class GetReaderStatusHandler
{
    public static ReaderStatusView Handle(GetReaderStatus query, IRebuildLedger ledger)
    {
        var (last, lastWrittenAt) = ledger.Current;
        return new ReaderStatusView(
            last?.Outcome.ToString(),
            last?.At,
            lastWrittenAt,
            last?.ErrorKind,
            last?.ErrorSince,
            last?.Jobs,
            last?.Factories);
    }
}
