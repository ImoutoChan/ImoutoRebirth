using ImoutoRebirth.Lamia.Application.Cqrs;
using ImoutoRebirth.Lamia.Application.Services;
using ImoutoRebirth.Lamia.MessageContracts;
using MassTransit;
using MediatR;

namespace ImoutoRebirth.Lamia.UI;

public class ExtractFileMetadataCommandConsumer : IConsumer<ExtractFileMetadataCommand>
{
    private readonly IMediator _mediator;
    private readonly ExtractionActivity _activity;

    public ExtractFileMetadataCommandConsumer(IMediator mediator, ExtractionActivity activity)
    {
        _mediator = mediator;
        _activity = activity;
    }

    public Task Consume(ConsumeContext<ExtractFileMetadataCommand> context)
    {
        var command = new ExtractMetadataCommand(context.Message.FileId, context.Message.FileFullName);
        return _activity.Track(() => _mediator.Send(command));
    }
}
