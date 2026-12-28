using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using ImoutoRebirth.Arachne.MessageContracts;
using ImoutoRebirth.Lamia.MessageContracts;
using ImoutoRebirth.Lilin.Application.TagSourceSlice;
using ImoutoRebirth.Lilin.MessageContracts;
using ImoutoRebirth.Meido.MessageContracts;
using MassTransit;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ImoutoRebirth.Lilin.UI.WebApi;

internal static class TagSourceEndpoints
{
    private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ConnectionTimeout = TimeSpan.FromSeconds(20);

    public static void MapTagSourceEndpoints(this WebApplication app)
    {
        var sources = app.MapGroup("/tag-sources");

        sources.MapGet("", (IMediator mediator, CancellationToken ct)
                => mediator.Send(new TagSourcesQuery(), ct))
            .WithName("GetTagSources");

        sources.MapPost("", (CreateTagSourceCommand command, IMediator mediator, CancellationToken ct)
                => mediator.Send(command, ct))
            .WithName("CreateTagSource");

        sources.MapPut("/{sourceId:int}", (int sourceId, UpdateTagSourceRequest request, IMediator mediator, CancellationToken ct)
                => mediator.Send(new UpdateTagSourceCommand(sourceId, request.Name, request.IsArchived), ct))
            .WithName("UpdateTagSource");

        sources.MapGet("/parsing", GetParsingAsync)
            .WithName("GetSourceParsing");

        sources.MapPost("/connections", TestConnectionsAsync)
            .WithName("TestSourceConnections");

        sources.MapPost("/{sourceId:int}/connection", TestConnectionAsync)
            .WithName("TestSourceConnection");
    }

    private static async Task<IReadOnlyCollection<SourceParsingState>> GetParsingAsync(IBus bus, CancellationToken ct)
    {
        var meidoTask = TryRequestAsync<GetSourceParsingStates, SourceParsingStates>(bus, new(), StatusTimeout, ct);
        var arachneTask = TryRequestAsync<GetSearchEngineStates, SearchEngineStates>(bus, new(), StatusTimeout, ct);
        var lamiaTask = TryRequestAsync<GetExtractionState, ExtractionState>(bus, new(), StatusTimeout, ct);

        await Task.WhenAll(meidoTask, arachneTask, lamiaTask);

        var meido = await meidoTask;
        var arachne = await arachneTask;
        var lamia = await lamiaTask;

        var results = Enum.GetValues<SearchEngineType>()
            .Select(source =>
            {
                var sourceId = (int)source;
                var engine = arachne?.Sources.FirstOrDefault(x => x.SourceId == sourceId);
                var info = meido?.Sources.FirstOrDefault(x => x.SourceId == sourceId);
                var isLoadingHistory = engine is { IsReadingTagHistory: true } or { IsReadingNoteHistory: true };

                var parser = engine switch
                {
                    { IsParsing: true } => SourceParserStatus.Active,
                    { IsAvailable: false } => SourceParserStatus.Paused,
                    { IsReadingTagHistory: true } or { IsReadingNoteHistory: true } => SourceParserStatus.History,
                    { IsAvailable: true } => SourceParserStatus.Ready,
                    { IsAvailable: null } => SourceParserStatus.Checking,
                    _ => SourceParserStatus.Unknown
                };

                return new SourceParsingState(
                    sourceId,
                    parser,
                    info?.Pending,
                    info?.Errors,
                    info?.HistoryEnabled == true,
                    isLoadingHistory,
                    info?.LastTagHistoryId,
                    info?.LastTagUpdateAt,
                    info?.LastNoteUpdateAt);
            })
            .ToList();

        var lamiaStatus = lamia?.IsParsing switch
        {
            true => SourceParserStatus.Active,
            false => SourceParserStatus.Ready,
            null => SourceParserStatus.Unknown
        };
        results.Add(new SourceParsingState((int)MetadataSource.Lamia, lamiaStatus, null, null, false, false));

        return results;
    }

    private static async Task<IReadOnlyCollection<SourceConnectionResult>> TestConnectionsAsync(
        IBus bus,
        CancellationToken ct)
    {
        var response = await TryRequestAsync<CheckSourceConnections, SourceConnectionResults>(
            bus,
            new(),
            ConnectionTimeout,
            ct);

        return response?.Results ?? [];
    }

    private static async Task<Results<Ok<SourceConnectionResult>, NotFound>> TestConnectionAsync(
        int sourceId,
        TestSourceConnectionRequest request,
        IBus bus,
        CancellationToken ct)
    {
        if (sourceId is < byte.MinValue or > byte.MaxValue || !Enum.IsDefined((SearchEngineType)sourceId))
            return TypedResults.NotFound();

        var source = (SearchEngineType)sourceId;
        var protectedCredentials = request.Credentials != null ? Protect(request.Credentials) : null;
        var result = await TryRequestAsync<CheckSourceConnection, SourceConnectionResult>(
            bus,
            new(source, protectedCredentials),
            ConnectionTimeout,
            ct);

        return TypedResults.Ok(
            result ?? new SourceConnectionResult(sourceId, SourceConnectionStatus.Unavailable, "Arachne did not respond."));
    }

    private static string Protect(IReadOnlyDictionary<string, string> credentials)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();

        var bytes = JsonSerializer.SerializeToUtf8Bytes(credentials);
        return Convert.ToBase64String(ProtectedData.Protect(bytes, null, DataProtectionScope.LocalMachine));
    }

    private static async Task<TResponse?> TryRequestAsync<TRequest, TResponse>(
        IBus bus,
        TRequest request,
        TimeSpan timeout,
        CancellationToken ct)
        where TRequest : class
        where TResponse : class
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);

        try
        {
            var client = bus.CreateRequestClient<TRequest>(timeout);
            var response = await client.GetResponse<TResponse>(request, cts.Token);
            return response.Message;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }
}

public record UpdateTagSourceRequest(string Name, [property: JsonRequired] bool IsArchived);

public record TestSourceConnectionRequest(IReadOnlyDictionary<string, string>? Credentials = null);

public record SourceParsingState(
    int SourceId,
    SourceParserStatus Parser,
    long? Pending,
    long? Errors,
    bool HistoryEnabled,
    bool IsLoadingHistory,
    int? LastTagHistoryId = null,
    DateTimeOffset? LastTagUpdateAt = null,
    DateTimeOffset? LastNoteUpdateAt = null);

public enum SourceParserStatus
{
    Unknown,
    Ready,
    Active,
    Paused,
    History,
    Checking
}
