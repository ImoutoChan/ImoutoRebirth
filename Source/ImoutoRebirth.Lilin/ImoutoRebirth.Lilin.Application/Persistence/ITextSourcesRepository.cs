using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;

namespace ImoutoRebirth.Lilin.Application.Persistence;

public interface ITextSourcesRepository
{
    Task<TextSources> Get(CancellationToken ct);

    Task<TextSources> GetForBinding(IReadOnlyCollection<int> sourceIds, CancellationToken ct);

    Task<TextSources> GetForUpdate(CancellationToken ct);

    void Save(TextSources sources);
}
