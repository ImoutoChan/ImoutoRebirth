using ImoutoRebirth.Arachne.Core.Models;

namespace ImoutoRebirth.Arachne.Core.InfrastructureContracts;

public interface ISourceConnectionTester
{
    Task<SourceConnectionCheck> TestAsync(
        SearchEngineType source,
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
