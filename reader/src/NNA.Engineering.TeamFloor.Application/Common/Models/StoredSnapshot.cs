namespace NNA.Engineering.TeamFloor.Application.Common.Models;

/// <summary>What the store holds, and the ETag to make the next write conditional on.</summary>
public sealed record StoredSnapshot(ReadOnlyMemory<byte> Data, string ETag);
