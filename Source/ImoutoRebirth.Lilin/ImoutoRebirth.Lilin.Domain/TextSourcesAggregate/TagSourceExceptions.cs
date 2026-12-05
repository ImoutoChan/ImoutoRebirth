using ImoutoRebirth.Common;

namespace ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;

public class TagSourceNotFoundException : DomainException
{
    public TagSourceNotFoundException(int sourceId) : base($"Unknown tag source ID {sourceId}.")
    {
        SourceId = sourceId;
    }

    public int SourceId { get; }
}

public class BuiltInTagSourceException : DomainException
{
    public BuiltInTagSourceException(int sourceId) : base($"Built-in tag source ID {sourceId} cannot be changed.")
    {
        SourceId = sourceId;
    }

    public int SourceId { get; }
}
