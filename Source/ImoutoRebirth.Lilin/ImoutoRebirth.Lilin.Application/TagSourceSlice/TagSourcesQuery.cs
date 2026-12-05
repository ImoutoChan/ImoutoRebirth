using ImoutoRebirth.Common.Cqrs.Abstract;
using ImoutoRebirth.Lilin.Application.Persistence;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;

namespace ImoutoRebirth.Lilin.Application.TagSourceSlice;

public record TagSourcesQuery : IQuery<IReadOnlyCollection<TagSource>>;

internal class TagSourcesQueryHandler
    : IQueryHandler<TagSourcesQuery, IReadOnlyCollection<TagSource>>
{
    private readonly ITextSourcesRepository _repository;

    public TagSourcesQueryHandler(ITextSourcesRepository repository) => _repository = repository;

    public async Task<IReadOnlyCollection<TagSource>> Handle(TagSourcesQuery query, CancellationToken ct)
    {
        var textSources = await _repository.Get(ct);

        return textSources.Sources
            .OrderByDescending(x => x.IsBuiltIn)
            .ThenBy(x => x.Name)
            .ThenBy(x => x.Id)
            .ToArray();
    }
}
