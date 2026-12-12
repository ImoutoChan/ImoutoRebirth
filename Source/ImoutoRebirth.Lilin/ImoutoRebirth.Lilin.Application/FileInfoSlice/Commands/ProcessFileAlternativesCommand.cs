using ImoutoRebirth.Common.Application;
using ImoutoRebirth.Common.Cqrs.Abstract;
using ImoutoRebirth.Common.Cqrs.Behaviors;
using ImoutoRebirth.Lilin.Application.Persistence;
using ImoutoRebirth.Meido.MessageContracts;
using MediatR;

namespace ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;

[CommandQuery(noTransaction: true)]
public record ProcessFileAlternativesCommand(Guid FileId, IReadOnlyList<AlternativeFile> Alternatives) : ICommand;

internal class ProcessFileAlternativesCommandHandler : ICommandHandler<ProcessFileAlternativesCommand>
{
    private readonly IMediator _mediator;
    private readonly IDistributedCommandBus _bus;
    private readonly IFileAlternativesRepository _alternatives;

    public ProcessFileAlternativesCommandHandler(
        IMediator mediator,
        IDistributedCommandBus bus,
        IFileAlternativesRepository alternatives)
    {
        _mediator = mediator;
        _bus = bus;
        _alternatives = alternatives;
    }

    public async Task Handle(ProcessFileAlternativesCommand command, CancellationToken ct)
    {
        var pending = await _mediator.Send(
            new SynchronizeFileAlternativesCommand(command.FileId, command.Alternatives),
            ct);

        foreach (var item in pending)
        {
            await _bus.SendAsync(new NewFileCommand(item.Md5, item.Id, item.Md5), ct);
            await _alternatives.MarkSearchSent(item.Id, ct);
        }
    }
}
