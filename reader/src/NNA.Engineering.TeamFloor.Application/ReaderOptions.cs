using System.ComponentModel.DataAnnotations;

namespace NNA.Engineering.TeamFloor.Application;

/// <summary>How the reader paces itself. Bound from the <c>Reader</c> section.</summary>
public sealed class ReaderOptions
{
    public const string Section = "Reader";

    /// <summary>An unchanged snapshot is written again once the stored one is this old, so the floor can tell a quiet team from a stopped reader.</summary>
    [Range(10, 3600, ErrorMessage = "Reader:HeartbeatSeconds must be between 10 and 3600")]
    public int HeartbeatSeconds { get; set; } = 50;

    /// <summary>How often the ticker asks for a rebuild.</summary>
    [Range(15, 600, ErrorMessage = "Reader:TickSeconds must be between 15 and 600")]
    public int TickSeconds { get; set; } = 60;

    /// <summary>How long a doorbell waits before its rebuild, so the factory's writes to Jira can land.</summary>
    [Range(0, 20, ErrorMessage = "Reader:SettleSeconds must be between 0 and 20")]
    public int SettleSeconds { get; set; } = 5;

    /// <summary>How long a finished job stays on the floor.</summary>
    [Range(0, 365, ErrorMessage = "Reader:DoneHideDays must be between 0 and 365")]
    public int DoneHideDays { get; set; } = 7;
}
