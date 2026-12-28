using System.Security.Cryptography;
using System.Text.Json;
using ImoutoRebirth.Arachne.Core.InfrastructureContracts;
using ImoutoRebirth.Arachne.MessageContracts;
using MassTransit;
using CoreEngine = ImoutoRebirth.Arachne.Core.Models.SearchEngineType;

namespace ImoutoRebirth.Arachne.Service.Consumers;

public class CheckSourceConnectionConsumer : IConsumer<CheckSourceConnections>, IConsumer<CheckSourceConnection>
{
    private readonly IReadOnlyDictionary<CoreEngine, IAvailabilityProvider> _providers;

    public CheckSourceConnectionConsumer(IEnumerable<IAvailabilityProvider> availabilityProviders)
        => _providers = availabilityProviders.ToDictionary(x => x.ForType);

    public async Task Consume(ConsumeContext<CheckSourceConnections> context)
    {
        var results = await Task.WhenAll(
            Enum.GetValues<CoreEngine>().Select(source => TestAsync(source, null, context.CancellationToken)));

        await context.RespondAsync(new SourceConnectionResults(results));
    }

    public async Task Consume(ConsumeContext<CheckSourceConnection> context)
    {
        var source = (CoreEngine)context.Message.Source;
        if (!Enum.IsDefined(source))
        {
            await context.RespondAsync(
                new SourceConnectionResult((int)context.Message.Source, SourceConnectionStatus.NotConfigured, "Unknown source."));
            return;
        }

        IReadOnlyDictionary<string, string>? credentials = null;
        if (context.Message.ProtectedCredentials != null)
        {
            try
            {
                credentials = Unprotect(context.Message.ProtectedCredentials);
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException)
            {
                await context.RespondAsync(
                    new SourceConnectionResult((int)source, SourceConnectionStatus.Unavailable, "Could not read credentials."));
                return;
            }
        }

        var result = await TestAsync(source, credentials, context.CancellationToken);
        await context.RespondAsync(result);
    }

    private static IReadOnlyDictionary<string, string> Unprotect(string protectedCredentials)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();

        var bytes = ProtectedData.Unprotect(
            Convert.FromBase64String(protectedCredentials),
            null,
            DataProtectionScope.LocalMachine);

        return JsonSerializer.Deserialize<Dictionary<string, string>>(bytes)
               ?? throw new JsonException("Credentials payload is empty.");
    }

    private async Task<SourceConnectionResult> TestAsync(
        CoreEngine source,
        IReadOnlyDictionary<string, string>? credentials,
        CancellationToken ct)
    {
        if (!_providers.TryGetValue(source, out var provider))
            return new SourceConnectionResult((int)source, SourceConnectionStatus.NotConfigured, "Unknown source.");

        var check = await provider.CreateAvailabilityChecker().CheckConnection(credentials, ct);
        return new SourceConnectionResult((int)source, (SourceConnectionStatus)check.Status, check.Message);
    }
}
