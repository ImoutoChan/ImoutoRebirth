using ImoutoRebirth.Meido.Domain;
using ImoutoRebirth.Meido.Domain.ParsingStatusAggregate;
using NodaTime;

namespace ImoutoRebirth.Meido.Application.Infrastructure;

public interface IParsingStatusRepository
{
    ValueTask Add(ParsingStatus parsingStatus);

    Task<bool> TryAddFallback(ParsingStatus parsingStatus, CancellationToken ct);

    ValueTask<ParsingStatus?> Get(Guid fileId, MetadataSource source);

    Task<IReadOnlyDictionary<MetadataSource, ParsingCounts>> GetCounts(CancellationToken ct);

    Task<IReadOnlyCollection<ParsingStatus>> GetBySourcePostIds(
        IReadOnlyCollection<string> postIds,
        MetadataSource source);

    Task<IReadOnlyCollection<ParsingStatus>> GetFaultedParsingStatuses(Instant earlierThan);
}

public record ParsingCounts(long Pending, long Errors);
