using ImoutoRebirth.Meido.Application.Infrastructure;
using ImoutoRebirth.Meido.Domain;
using ImoutoRebirth.Meido.Domain.ParsingStatusAggregate;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace ImoutoRebirth.Meido.DataAccess.Repositories;

internal class ParsingStatusRepository : IParsingStatusRepository
{
    private readonly MeidoDbContext _meidoDbContext;

    public ParsingStatusRepository(MeidoDbContext meidoDbContext) => _meidoDbContext = meidoDbContext;

    public async ValueTask Add(ParsingStatus parsingStatus)
        => await _meidoDbContext.ParsingStatuses.AddAsync(parsingStatus);

    public async Task<bool> TryAddFallback(ParsingStatus parsingStatus, CancellationToken ct)
    {
        await _meidoDbContext.SaveChangesAsync(ct);

        var rowsAffected = await _meidoDbContext.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO "ParsingStatuses" ("FileId", "Source", "Md5", "FileName", "Status",
                                            "UpdatedAt", "AddedOn", "ModifiedOn")
             VALUES ({parsingStatus.FileId}, {(int)parsingStatus.Source}, {parsingStatus.Md5},
                     {parsingStatus.FileName}, {(int)parsingStatus.Status},
                     {parsingStatus.UpdatedAt}, {parsingStatus.UpdatedAt}, {parsingStatus.UpdatedAt})
             ON CONFLICT ("FileId", "Source") DO NOTHING
             """,
            ct);

        return rowsAffected == 1;
    }

    public ValueTask<ParsingStatus?> Get(Guid fileId, MetadataSource source)
        => _meidoDbContext.ParsingStatuses.FindAsync(fileId, source);

    public async Task<IReadOnlyDictionary<MetadataSource, ParsingCounts>> GetCounts(CancellationToken ct)
    {
        var rows = await _meidoDbContext.ParsingStatuses
            .Where(x => x.Status == Status.SearchRequested
                        || x.Status == Status.UpdateRequested
                        || x.Status == Status.SearchFailed)
            .GroupBy(x => new { x.Source, x.Status })
            .Select(group => new { group.Key.Source, group.Key.Status, Count = group.LongCount() })
            .ToListAsync(ct);

        return rows
            .GroupBy(x => x.Source)
            .ToDictionary(
                group => group.Key,
                group => new ParsingCounts(
                    group.Where(x => x.Status != Status.SearchFailed).Sum(x => x.Count),
                    group.Where(x => x.Status == Status.SearchFailed).Sum(x => x.Count)));
    }

    public async Task<IReadOnlyCollection<ParsingStatus>> GetBySourcePostIds(
        IReadOnlyCollection<string> postIds,
        MetadataSource source)
    {
        return await _meidoDbContext.ParsingStatuses
            .Where(x => x.Source == source && x.FileIdFromSource != null && postIds.Contains(x.FileIdFromSource))
            .ToListAsync();
    }

    public async Task<IReadOnlyCollection<ParsingStatus>> GetFaultedParsingStatuses(Instant earlierThan)
    {
        return await _meidoDbContext.ParsingStatuses
            .Where(x => StatusSet.AllFaulted.Contains(x.Status) && x.UpdatedAt < earlierThan)
            .ToListAsync();
    }
}
