using ImoutoRebirth.Meido.Application.Infrastructure;
using ImoutoRebirth.Meido.Domain;
using ImoutoRebirth.Meido.Domain.SourceActualizingStateAggregate;
using Microsoft.EntityFrameworkCore;

namespace ImoutoRebirth.Meido.DataAccess.Repositories;

internal class SourceActualizingStateRepository : ISourceActualizingStateRepository
{
    private readonly MeidoDbContext _meidoDbContext;

    public SourceActualizingStateRepository(MeidoDbContext meidoDbContext) => _meidoDbContext = meidoDbContext;

    public async Task<IReadOnlyCollection<SourceActualizingState>> GetAll(CancellationToken ct)
        => await _meidoDbContext.SourceActualizingStates.ToListAsync(ct);

    public Task<SourceActualizingState> GetForUpdate(MetadataSource forSource, CancellationToken ct)
        => _meidoDbContext.SourceActualizingStates
            .FromSql($"SELECT * FROM \"SourceActualizingStates\" WHERE \"Source\" = {(int)forSource} FOR UPDATE")
            .SingleAsync(ct);
}
