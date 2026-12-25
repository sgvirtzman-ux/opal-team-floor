using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application.Common.Interfaces;
using NNA.Engineering.TeamFloor.Application.Common.Options;

namespace NNA.Engineering.TeamFloor.Infrastructure.Factories;

/// <summary>
/// The factories' keys from the <c>Factories:Keys</c> settings: for a laptop, where there is no Key
/// Vault. With none set, no factory can send a heartbeat, and every factory's liveness stays unknown.
/// </summary>
internal sealed class ConfiguredFactoryKeySource(IOptions<FactoryOptions> options) : IFactoryKeySource
{
    public Task<IReadOnlyDictionary<string, string>> LoadAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(options.Value.Keys, StringComparer.Ordinal));
}
