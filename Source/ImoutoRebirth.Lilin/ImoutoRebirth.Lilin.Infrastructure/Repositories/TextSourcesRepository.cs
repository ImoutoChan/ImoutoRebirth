using ImoutoRebirth.Lilin.Application.Persistence;
using ImoutoRebirth.Lilin.DataAccess;
using ImoutoRebirth.Lilin.DataAccess.Entities;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;
using ImoutoRebirth.Lilin.Infrastructure.Mappers;
using Microsoft.EntityFrameworkCore;

namespace ImoutoRebirth.Lilin.Infrastructure.Repositories;

internal class TextSourcesRepository : ITextSourcesRepository
{
    private readonly LilinDbContext _dbContext;

    public TextSourcesRepository(LilinDbContext dbContext) => _dbContext = dbContext;

    public Task<TextSources> Get(CancellationToken ct)
        => Load(_dbContext.TagSources.AsNoTracking(), ct);

    public Task<TextSources> GetForBinding(IReadOnlyCollection<int> sourceIds, CancellationToken ct)
    {
        if (sourceIds.All(id => WellKnownTagSources.Find(id) is not null))
            return Get(ct);

        return Load(_dbContext.TagSources.FromSqlRaw("""SELECT * FROM "TagSources" FOR SHARE""").AsNoTracking(), ct);
    }

    public async Task<TextSources> GetForUpdate(CancellationToken ct)
    {
        await _dbContext.Database.ExecuteSqlRawAsync(
            """LOCK TABLE "TagSources" IN SHARE ROW EXCLUSIVE MODE""",
            ct);

        return await Load(_dbContext.TagSources, ct);
    }

    public void Save(TextSources sources)
    {
        var entities = _dbContext.TagSources.Local.ToDictionary(x => x.Id);

        foreach (var source in sources.Sources)
        {
            if (entities.TryGetValue(source.Id, out var entity))
            {
                entity.Name = source.Name;
                entity.IsArchived = source.IsArchived;
            }
            else
            {
                _dbContext.TagSources.Add(new TagSourceEntity
                {
                    Id = source.Id,
                    Name = source.Name,
                    IsBuiltIn = source.IsBuiltIn,
                    IsArchived = source.IsArchived
                });
            }
        }
    }

    private static async Task<TextSources> Load(IQueryable<TagSourceEntity> query, CancellationToken ct)
    {
        var entities = await query.ToListAsync(ct);
        return new TextSources(entities.Select(x => x.ToModel()).ToArray());
    }
}
