namespace NNA.Engineering.TeamFloor.Application.Common.Exceptions;

/// <summary>The snapshot could not be read or written. The message names the failure, never a secret.</summary>
public class SnapshotStoreException : Exception
{
    public SnapshotStoreException()
        : base("the snapshot store failed")
    {
    }

    public SnapshotStoreException(string message)
        : base(message)
    {
    }

    public SnapshotStoreException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>A conditional write lost: someone else wrote the snapshot since it was read.</summary>
public sealed class SnapshotConflictException : SnapshotStoreException
{
    public SnapshotConflictException()
        : base("the snapshot changed since it was read")
    {
    }

    public SnapshotConflictException(string message)
        : base(message)
    {
    }

    public SnapshotConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
