using System.Data;
using ImoutoRebirth.Common.Cqrs.Abstract;
using ImoutoRebirth.Common.Cqrs.Behaviors;
using ImoutoRebirth.Lilin.Application.Persistence;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;

namespace ImoutoRebirth.Lilin.Application.TagSourceSlice;

[CommandQuery(IsolationLevel.ReadCommitted)]
public record CreateTagSourceCommand(string Name) : ICommand<TagSource>;

internal class CreateTagSourceCommandHandler : ICommandHandler<CreateTagSourceCommand, TagSource>
{
    private readonly ITextSourcesRepository _repository;

    public CreateTagSourceCommandHandler(ITextSourcesRepository repository) => _repository = repository;

    public async Task<TagSource> Handle(CreateTagSourceCommand command, CancellationToken ct)
    {
        var sources = await _repository.GetForUpdate(ct);
        var source = sources.Add(command.Name);
        _repository.Save(sources);

        return source;
    }
}
