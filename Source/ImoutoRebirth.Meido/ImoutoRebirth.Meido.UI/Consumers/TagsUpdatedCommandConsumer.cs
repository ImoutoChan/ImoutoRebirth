using ImoutoRebirth.Arachne.MessageContracts;
using ImoutoRebirth.Meido.Application.SourceActualizingStateSlice.Commands;
using ImoutoRebirth.Meido.Domain;
using ImoutoRebirth.Meido.MessageContracts;
using MassTransit;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ImoutoRebirth.Meido.UI.Consumers;

public class TagsUpdatedCommandConsumer : IConsumer<TagsUpdatedCommand>
{
    private readonly IMediator _mediator;
    private readonly ILogger<TagsUpdatedCommandConsumer> _logger;

    public TagsUpdatedCommandConsumer(IMediator mediator, ILogger<TagsUpdatedCommandConsumer> logger)
    {
        _mediator = mediator;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<TagsUpdatedCommand> context)
    {
        if (!context.Message.PostIds.Any())
        {
            _logger.LogDebug("No tag history changes for {Source}", (MetadataSource)context.Message.SourceId);
            return;
        }

        var command = new MarkTagsUpdatedCommand(
            (MetadataSource)context.Message.SourceId,
            context.Message.PostIds.Distinct().ToList(),
            context.Message.LastHistoryId,
            context.Message.ExpectedHistoryId,
            context.GetRetryAttempt() > 0);

        var ct = context.CancellationToken;
        var canContinue = await _mediator.Send(command, ct);

        if (canContinue && context.Message.HasMore && command.Source == MetadataSource.Danbooru)
            await context.Send(new LoadDanbooruTagHistoryCommand(command.LastHistoryId), ct);
    }
}
