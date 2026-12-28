using ImoutoRebirth.Arachne.Core.InfrastructureContracts;

namespace ImoutoRebirth.Arachne.Infrastructure.Availability;

internal class AlwaysUnavailableChecker : IAvailabilityChecker
{
    public Task<bool> IsAvailable(CancellationToken ct) => Task.FromResult(false);

    public Task<SourceConnectionCheck> CheckConnection(
        IReadOnlyDictionary<string, string>? credentials,
        CancellationToken ct)
        => Task.FromResult(new SourceConnectionCheck(SourceConnectionState.Unavailable, "The source is unavailable."));
}
