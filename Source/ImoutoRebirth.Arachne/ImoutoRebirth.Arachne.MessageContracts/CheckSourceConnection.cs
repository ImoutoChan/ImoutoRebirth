namespace ImoutoRebirth.Arachne.MessageContracts;

public record CheckSourceConnections;

public record CheckSourceConnection(
    SearchEngineType Source,
    string? ProtectedCredentials = null);

public record SourceConnectionResults(IReadOnlyCollection<SourceConnectionResult> Results);

public record SourceConnectionResult(
    int SourceId,
    SourceConnectionStatus Status,
    string Message);

public enum SourceConnectionStatus
{
    Unavailable,
    Authenticated,
    Reachable,
    NotConfigured,
    InvalidCredentials
}
