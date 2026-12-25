using NNA.Engineering.TeamFloor.Application.Common.Exceptions;

namespace NNA.Engineering.TeamFloor.Application.Common.Interfaces;

/// <summary>Where the factories' heartbeat keys are kept: Key Vault in Azure, settings on a laptop.</summary>
public interface IFactoryKeySource
{
    /// <summary>Every factory that may send a heartbeat, with its key. A revoked key isn't among them.</summary>
    /// <exception cref="FactoryKeysException">The keys could not be read.</exception>
    Task<IReadOnlyDictionary<string, string>> LoadAsync(CancellationToken cancellationToken);
}
