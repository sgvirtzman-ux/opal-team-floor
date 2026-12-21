using System.Text.RegularExpressions;

namespace NNA.Engineering.TeamFloor.Domain.Snapshots.Allowlist;

/// <summary>
/// The shapes a value must have to reach a screen. Anchored with \z, so a trailing newline doesn't
/// slip through, and with [0-9] rather than \d, so only ASCII digits count.
/// </summary>
internal static partial class Patterns
{
    private const int TimeoutMs = 100;
    private const RegexOptions Options = RegexOptions.CultureInvariant;

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 ._-]{0,39}\z", Options, TimeoutMs)]
    public static partial Regex FactoryName();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,119}\z", Options, TimeoutMs)]
    public static partial Regex JobId();

    [GeneratedRegex(@"^[a-z][a-z-]{0,39}\z", Options, TimeoutMs)]
    public static partial Regex Stage();

    /// <summary>A verdict, a reviewer, a cause, a surface.</summary>
    [GeneratedRegex(@"^[A-Za-z][A-Za-z-]{0,29}\z", Options, TimeoutMs)]
    public static partial Regex Word();

    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,6})?(Z|[+-][0-9]{2}:[0-9]{2})\z", Options, TimeoutMs)]
    public static partial Regex Time();

    [GeneratedRegex(@"^[A-Z][A-Z0-9_]{1,19}-[0-9]{1,9}\z", Options, TimeoutMs)]
    public static partial Regex TicketKey();

    [GeneratedRegex(@"^https://[^\s<>""'`\\]{1,500}\z", Options, TimeoutMs)]
    public static partial Regex HttpsUrl();
}
