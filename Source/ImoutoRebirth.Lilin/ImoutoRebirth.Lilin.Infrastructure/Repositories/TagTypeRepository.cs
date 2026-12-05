using ImoutoRebirth.Lilin.Application.Persistence;
using ImoutoRebirth.Lilin.Domain.TagTypeAggregate;
using ImoutoRebirth.Lilin.DataAccess;
using ImoutoRebirth.Lilin.DataAccess.Entities;
using ImoutoRebirth.Lilin.Infrastructure.Mappers;
using Microsoft.EntityFrameworkCore;

namespace ImoutoRebirth.Lilin.Infrastructure.Repositories;

internal class TagTypeRepository : ITagTypeRepository
{
    private readonly LilinDbContext _lilinDbContext;

    public TagTypeRepository(LilinDbContext lilinDbContext) => _lilinDbContext = lilinDbContext;

    public async Task<TagType> Get(string name, CancellationToken ct)
        => (await GetOrCreateBatch([name], ct)).Single();

    public async Task<IReadOnlyCollection<TagType>> GetOrCreateBatch(
        IReadOnlyCollection<string> names,
        CancellationToken ct)
    {
        var query = _lilinDbContext.TagTypes.Where(x => names.Contains(x.Name));
        var types = await query.ToListAsync(ct);
        var missing = names.Except(types.Select(x => x.Name)).ToArray();

        if (missing.Length > 0)
        {
            await _lilinDbContext.LockNames(missing.Select(x => $"type:{x}").ToArray(), ct);
            types = await query.ToListAsync(ct);

            foreach (var name in missing.Except(types.Select(x => x.Name)))
            {
                var type = new TagTypeEntity { Id = Guid.NewGuid(), Name = name };
                _lilinDbContext.TagTypes.Add(type);
                types.Add(type);
            }

            await _lilinDbContext.SaveChangesAsync(ct);
        }

        return types.Select(x => x.ToModel()).ToArray();
    }

    public async Task<TagType?> Get(Guid id, CancellationToken ct) 
        => (await _lilinDbContext.TagTypes.SingleOrDefaultAsync(x => x.Id == id, cancellationToken: ct))?.ToModel();

    public async Task<IReadOnlyCollection<TagType>> GetAll(CancellationToken ct) 
        => await _lilinDbContext.TagTypes.Select(x => x.ToModel()).ToArrayAsync(cancellationToken: ct);
}
