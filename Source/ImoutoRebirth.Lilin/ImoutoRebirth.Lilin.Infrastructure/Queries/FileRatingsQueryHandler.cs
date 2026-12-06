using ImoutoRebirth.Common.Cqrs.Abstract;
using ImoutoRebirth.Lilin.Application.FileInfoSlice.Queries;
using ImoutoRebirth.Lilin.DataAccess;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;
using Microsoft.EntityFrameworkCore;

namespace ImoutoRebirth.Lilin.Infrastructure.Queries;

internal class FileRatingsQueryHandler : IQueryHandler<FileRatingsQuery, IReadOnlyCollection<FileRating>>
{
    private readonly LilinDbContext _db;

    public FileRatingsQueryHandler(LilinDbContext db) => _db = db;

    public async Task<IReadOnlyCollection<FileRating>> Handle(FileRatingsQuery request, CancellationToken ct)
    {
        var tags = await _db.FileTags
            .Where(x => request.FileIds.Contains(x.FileId)
                        && WellKnownTagSources.Ids.Contains(x.Source)
                        && (x.Tag!.Name == "Favorite" || x.Tag.Name == "Rate"))
            .Select(x => new { x.FileId, x.Tag!.Name, x.Value })
            .ToListAsync(ct);

        return tags.GroupBy(x => x.FileId)
            .Select(group => new FileRating(
                group.Key,
                group.Any(x => x.Name == "Favorite"),
                int.TryParse(group.FirstOrDefault(x => x.Name == "Rate")?.Value, out var rating) ? rating : 0))
            .ToList();
    }
}
