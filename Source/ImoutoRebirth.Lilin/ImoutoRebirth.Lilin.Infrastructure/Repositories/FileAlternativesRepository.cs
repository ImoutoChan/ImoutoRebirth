using ImoutoRebirth.Common;
using ImoutoRebirth.Common.EntityFrameworkCore;
using ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;
using ImoutoRebirth.Lilin.Application.Persistence;
using ImoutoRebirth.Lilin.DataAccess;
using ImoutoRebirth.Lilin.DataAccess.Entities;
using ImoutoRebirth.Lilin.Domain.FileInfoAggregate;
using Microsoft.EntityFrameworkCore;

namespace ImoutoRebirth.Lilin.Infrastructure.Repositories;

internal class FileAlternativesRepository : IFileAlternativesRepository
{
    private readonly LilinDbContext _db;

    public FileAlternativesRepository(LilinDbContext db) => _db = db;

    public Task<AlternativeOwner?> GetOwner(Guid alternativeId, CancellationToken ct)
        => _db.FileAlternatives
            .Where(x => x.AlternativeFileId == alternativeId)
            .Select(x => new AlternativeOwner(x.FileId, x.Position != null))
            .SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyCollection<AlternativeFile>> Synchronize(
        Guid fileId,
        IReadOnlyList<AlternativeFile> alternatives,
        CancellationToken ct)
    {
        var existing = await _db.FileAlternatives
            .Where(x => x.FileId == fileId)
            .ToDictionaryAsync(x => x.AlternativeFileId, ct);
        var pending = new List<AlternativeFile>();

        for (var i = 0; i < alternatives.Count; i++)
        {
            var alternative = alternatives[i];
            if (!existing.Remove(alternative.Id, out var item))
            {
                item = new FileAlternativeEntity
                {
                    AlternativeFileId = alternative.Id,
                    FileId = fileId,
                    Md5 = alternative.Md5,
                    SearchPending = true
                };
                _db.FileAlternatives.Add(item);
            }

            item.Position = i;
            if (item.SearchPending)
                pending.Add(alternative);
        }

        foreach (var removed in existing.Values)
            removed.Position = null;

        await _db.SaveChangesAsync(ct);
        return pending;
    }

    public Task MarkSearchSent(Guid alternativeFileId, CancellationToken ct)
        => _db.FileAlternatives
            .Where(x => x.AlternativeFileId == alternativeFileId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SearchPending, false), ct);

    public async Task Store(AlternativeMetadata result, CancellationToken ct)
    {
        var data = StoredAlternativeMetadata.Serialize(result.Metadata);
        var existing = await _db.AlternativeFileMetadata.FindAsync([result.AlternativeFileId, result.Metadata.Source], ct);
        if (existing == null)
        {
            _db.AlternativeFileMetadata.Add(new AlternativeFileMetadataEntity
            {
                AlternativeFileId = result.AlternativeFileId,
                Source = result.Metadata.Source,
                Metadata = data
            });
        }
        else
        {
            existing.Metadata = data;
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task SetOrigin(Guid fileId, int source, Guid? alternativeFileId, CancellationToken ct)
    {
        var origin = await _db.AppliedFileAlternatives.FindAsync([fileId, source], ct);
        if (alternativeFileId == null)
        {
            if (origin != null)
                _db.AppliedFileAlternatives.Remove(origin);

            return;
        }

        if (origin == null)
        {
            origin = new AppliedFileAlternativeEntity { FileId = fileId, Source = source };
            _db.AppliedFileAlternatives.Add(origin);
        }

        origin.AlternativeFileId = alternativeFileId.Value;
    }

    public async Task<FileAlternativeSources> GetSources(Guid fileId, int? source, CancellationToken ct)
    {
        var applied = await _db.AppliedFileAlternatives
            .Where(x => x.FileId == fileId && (source == null || x.Source == source))
            .ToDictionaryAsync(x => x.Source, x => x.AlternativeFileId, ct);

        var matches = await (
            from alternative in _db.FileAlternatives
            join data in _db.AlternativeFileMetadata
                on alternative.AlternativeFileId equals data.AlternativeFileId
            where alternative.FileId == fileId && alternative.Position != null
                  && (source == null || data.Source == source)
            select new AlternativeMatch(data.Source, data.AlternativeFileId, alternative.Position!.Value))
            .ToArrayAsync(ct);

        return new FileAlternativeSources(matches, applied);
    }

    public async Task<IReadOnlyCollection<SourceMetadata>> GetMetadata(
        IReadOnlyCollection<AlternativeChange> changes,
        CancellationToken ct)
    {
        var selected = changes.Where(x => x.AlternativeFileId.HasValue).ToArray();
        if (selected.None())
            return [];

        var metadata = await _db.AlternativeFileMetadata
            .Where(x => _db.AsQueryable(selected)
                .Any(key => key.AlternativeFileId == x.AlternativeFileId && key.Source == x.Source))
            .ToDictionaryAsync(x => x.Source, x => x.Metadata, ct);

        return selected.Select(x => StoredAlternativeMetadata.Deserialize(x.Source, metadata[x.Source])).ToArray();
    }
}
