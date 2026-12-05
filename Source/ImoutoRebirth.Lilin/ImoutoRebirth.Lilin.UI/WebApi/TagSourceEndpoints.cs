using System.Text.Json.Serialization;
using ImoutoRebirth.Lilin.Application.TagSourceSlice;
using MediatR;
using Microsoft.AspNetCore.Builder;

namespace ImoutoRebirth.Lilin.UI.WebApi;

internal static class TagSourceEndpoints
{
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
    }
}

public record UpdateTagSourceRequest(string Name, [property: JsonRequired] bool IsArchived);
