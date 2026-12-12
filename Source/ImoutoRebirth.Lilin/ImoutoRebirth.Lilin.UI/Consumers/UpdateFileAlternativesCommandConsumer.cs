using ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;
using ImoutoRebirth.Lilin.MessageContracts;
using MassTransit;
using MediatR;

namespace ImoutoRebirth.Lilin.UI.Consumers;

public class UpdateFileAlternativesCommandConsumer : IConsumer<UpdateFileAlternativesCommand>
{
    private readonly IMediator _mediator;

    public UpdateFileAlternativesCommandConsumer(IMediator mediator) => _mediator = mediator;

    public async Task Consume(ConsumeContext<UpdateFileAlternativesCommand> context)
    {
        var message = context.Message;
        var command = new ProcessFileAlternativesCommand(
            message.FileId,
            message.Alternatives.Select(x => new AlternativeFile(x.Id, x.Md5)).ToArray());

        await _mediator.Send(command, context.CancellationToken);
    }
}
