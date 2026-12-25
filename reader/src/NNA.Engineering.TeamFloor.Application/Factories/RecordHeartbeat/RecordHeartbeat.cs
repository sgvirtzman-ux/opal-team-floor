namespace NNA.Engineering.TeamFloor.Application.Factories.RecordHeartbeat;

/// <summary>A factory said it is alive, or that it is stopping. Its key has been checked by now.</summary>
/// <param name="Factory">The factory's name.</param>
/// <param name="Stopped">True for a clean stop: the factory goes offline at once, as stopped.</param>
/// <param name="ReceivedAt">When the reader got it, by the reader's clock. The factory's own clock isn't trusted.</param>
public sealed record RecordHeartbeat(string Factory, bool Stopped, DateTimeOffset ReceivedAt)
{
    /// <summary>The <c>format</c> a heartbeat's body must carry.</summary>
    public const int Format = 1;
}
