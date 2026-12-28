using ImoutoRebirth.Arachne.Core.Models;

namespace ImoutoRebirth.Arachne.Core.InfrastructureContracts;

public interface IAvailabilityProvider
{
    SearchEngineType ForType { get; }

    IAvailabilityChecker CreateAvailabilityChecker();
}

public interface IAvailabilityChecker
{
    Task<bool> IsAvailable(CancellationToken ct);

    Task<SourceConnectionCheck> CheckConnection(
        IReadOnlyDictionary<string, string>? credentials,
        CancellationToken ct);
}

public record SourceConnectionCheck(SourceConnectionState Status, string Message);

public enum SourceConnectionState
{
    Unavailable,
    Authenticated,
    Reachable,
    NotConfigured,
    InvalidCredentials
}
