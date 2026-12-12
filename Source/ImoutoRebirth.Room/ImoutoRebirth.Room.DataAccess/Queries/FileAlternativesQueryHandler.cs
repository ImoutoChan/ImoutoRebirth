using ImoutoRebirth.Common.Cqrs.Abstract;
using ImoutoRebirth.Room.Application.Cqrs.CollectionFileSlice;
using ImoutoRebirth.Room.Database;
using Microsoft.EntityFrameworkCore;

namespace ImoutoRebirth.Room.DataAccess.Queries;

internal class FileAlternativesQueryHandler
    : IQueryHandler<FileAlternativesQuery, FileAlternatives?>
{
    private readonly RoomDbContext _roomDbContext;

    public FileAlternativesQueryHandler(RoomDbContext roomDbContext)
        => _roomDbContext = roomDbContext;

    public Task<FileAlternatives?> Handle(FileAlternativesQuery query, CancellationToken ct)
        => _roomDbContext.CollectionFiles
            .Where(x => x.Id == query.FileId)
            .Select(x => new FileAlternatives(
                x.Md5,
                _roomDbContext.CollectionFileAlternatives
                    .Where(a => a.CollectionFileId == x.Id)
                    .OrderBy(a => a.Position)
                    .Select(a => a.Md5)
                    .ToArray()))
            .SingleOrDefaultAsync(ct);
}
