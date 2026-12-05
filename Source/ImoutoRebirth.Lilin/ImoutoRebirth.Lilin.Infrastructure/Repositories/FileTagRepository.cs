using ImoutoRebirth.Lilin.Application.Persistence;
using ImoutoRebirth.Lilin.Domain.FileInfoAggregate;
using ImoutoRebirth.Lilin.DataAccess;
using ImoutoRebirth.Lilin.Infrastructure.Mappers;
using Microsoft.EntityFrameworkCore;

namespace ImoutoRebirth.Lilin.Infrastructure.Repositories;

internal class FileTagRepository : IFileTagRepository
{
    private readonly LilinDbContext _lilinDbContext;

    public FileTagRepository(LilinDbContext lilinDbContext) => _lilinDbContext = lilinDbContext;

    public async Task<IReadOnlyCollection<FileTag>> GetForFile(Guid fileId, CancellationToken ct)
    {
        var results = await _lilinDbContext.FileTags
            .Where(x => x.FileId == fileId)
            .AsNoTracking()
            .ToArrayAsync(cancellationToken: ct);

        return results.Select(x => x.ToModel()).ToArray();
    }

    public async Task Save(Guid fileId, IReadOnlyCollection<FileTag> tags)
    {
        var stored = await _lilinDbContext.FileTags.Where(x => x.FileId == fileId).ToArrayAsync();
        var remaining = tags.ToList();

        foreach (var row in stored)
        {
            if (!remaining.Remove(row.ToModel()))
                _lilinDbContext.FileTags.Remove(row);
        }

        _lilinDbContext.FileTags.AddRange(remaining.Select(x => x.ToNewEntity()));
        await _lilinDbContext.SaveChangesAsync();
    }
}
