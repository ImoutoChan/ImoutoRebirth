namespace ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;

public record TagSource(int Id, string Name, bool IsArchived)
{
    public bool IsBuiltIn => WellKnownTagSources.Ids.Contains(Id);
}
