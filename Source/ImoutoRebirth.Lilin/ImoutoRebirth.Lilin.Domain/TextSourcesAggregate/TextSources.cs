using ImoutoRebirth.Common;

namespace ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;

public class TextSources
{
    public const int MaxNameLength = 128;

    private readonly Dictionary<int, TagSource> _sources;

    public TextSources(IReadOnlyCollection<TagSource> sources)
        => _sources = sources.ToDictionary(x => x.Id);

    public IReadOnlyCollection<TagSource> Sources => _sources.Values;

    public void ValidateIds(IReadOnlyCollection<int> sourceIds, bool allowArchived = false)
    {
        foreach (var sourceId in sourceIds)
        {
            var source = GetSource(sourceId);
            if (!allowArchived && source.IsArchived)
                throw new DomainException($"Tag source ID {sourceId} is archived.");
        }
    }

    public TagSource Add(string name)
    {
        name = NormalizeName(name);
        EnsureNameIsAvailable(name);

        var sourceId = WellKnownTagSources.FirstCustomId;
        while (_sources.ContainsKey(sourceId))
            sourceId = checked(sourceId + 1);

        var source = new TagSource(sourceId, name, IsArchived: false);
        _sources.Add(sourceId, source);

        return source;
    }

    public void Update(int sourceId, string name, bool isArchived)
    {
        name = NormalizeName(name);

        var source = GetSource(sourceId);
        if (source.IsBuiltIn)
            throw new BuiltInTagSourceException(sourceId);

        EnsureNameIsAvailable(name, sourceId);

        _sources[sourceId] = source with { Name = name, IsArchived = isArchived };
    }

    private void EnsureNameIsAvailable(string name, int? currentSourceId = null)
    {
        if (_sources.Values.Any(x => x.Id != currentSourceId && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new TagSourceNameAlreadyExistsException();
    }

    private TagSource GetSource(int sourceId)
        => _sources.TryGetValue(sourceId, out var source) ? source : throw new TagSourceNotFoundException(sourceId);

    private static string NormalizeName(string name)
    {
        var normalized = name?.Trim();
        if (string.IsNullOrEmpty(normalized) || normalized.Length > MaxNameLength)
            throw new DomainException($"Provide a source name of up to {MaxNameLength} characters.");

        return normalized;
    }
}
