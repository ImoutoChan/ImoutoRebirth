using System.Data;
using ImoutoRebirth.Common.Cqrs.Abstract;
using ImoutoRebirth.Common.Cqrs.Behaviors;
using ImoutoRebirth.Lilin.Application.Persistence;

namespace ImoutoRebirth.Lilin.Application.TagSourceSlice;

[CommandQuery(IsolationLevel.ReadCommitted)]
public record UpdateTagSourceCommand(int SourceId, string Name, bool IsArchived) : ICommand;

internal class UpdateTagSourceCommandHandler : ICommandHandler<UpdateTagSourceCommand>
{
    private readonly ITextSourcesRepository _repository;

    public UpdateTagSourceCommandHandler(ITextSourcesRepository repository) => _repository = repository;

    public async Task Handle(UpdateTagSourceCommand command, CancellationToken ct)
    {
        var sources = await _repository.GetForUpdate(ct);
        sources.Update(command.SourceId, command.Name, command.IsArchived);

        _repository.Save(sources);
    }
}
