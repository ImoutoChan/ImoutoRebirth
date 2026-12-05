using ImoutoRebirth.Lilin.DataAccess.Entities;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;

namespace ImoutoRebirth.Lilin.Infrastructure.Mappers;

internal static class TagSourceMapper
{
    public static TagSource ToModel(this TagSourceEntity entity)
        => new(entity.Id, entity.Name, entity.IsBuiltIn, entity.IsArchived);
}
