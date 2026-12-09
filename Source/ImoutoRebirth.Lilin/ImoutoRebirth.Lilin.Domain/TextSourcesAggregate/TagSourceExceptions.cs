using ImoutoRebirth.Common;

namespace ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;

public class TagSourceNameAlreadyExistsException : DomainException
{
    public TagSourceNameAlreadyExistsException() : base("A tag source with this name already exists.")
    {
    }
}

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
