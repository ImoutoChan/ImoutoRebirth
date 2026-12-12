using ImoutoRebirth.Common;
using ImoutoRebirth.Common.Domain;
using ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;
using ImoutoRebirth.Lilin.Application.Persistence;
using ImoutoRebirth.Lilin.Domain.FileInfoAggregate;
using ImoutoRebirth.Lilin.Domain.TagAggregate;
using ImoutoRebirth.Lilin.Domain.TagTypeAggregate;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;
using FileInfo = ImoutoRebirth.Lilin.Domain.FileInfoAggregate.FileInfo;

namespace ImoutoRebirth.Lilin.Application.FileInfoSlice;

internal class FileMetadataUpdater : IFileMetadataUpdater
{
    private readonly IFileAlternativesRepository _alternatives;
    private readonly ITagTypeRepository _tagTypeRepository;
    private readonly ITagRepository _tagRepository;

    public FileMetadataUpdater(
        IFileAlternativesRepository alternatives,
        ITagTypeRepository tagTypeRepository,
        ITagRepository tagRepository)
    {
        _alternatives = alternatives;
        _tagTypeRepository = tagTypeRepository;
        _tagRepository = tagRepository;
    }

    public async Task<bool> ApplyAlternatives(FileInfo original, AlternativeMetadata? update, CancellationToken ct)
    {
        var sources = await _alternatives.GetSources(original.FileId, update?.Metadata.Source, ct);
        var changes = sources.SelectChanges(original, update?.AlternativeFileId);
        if (changes.None())
            return false;

        var metadata = update != null && changes.All(x => x.AlternativeFileId == update.AlternativeFileId)
            ? [update.Metadata]
            : await _alternatives.GetMetadata(changes, ct);
        var tags = await PrepareTags(original.FileId, metadata, ct);
        var tagsBySource = tags.ToLookup(x => x.Source);
        var notesBySource = metadata
            .SelectMany(x => PrepareNotes(original.FileId, x.Source, x.Notes))
            .ToLookup(x => x.Source);

        foreach (var change in changes)
        {
            await _alternatives.SetOrigin(original.FileId, change.Source, change.AlternativeFileId, ct);
            original.ApplyMetadata(
                change.Source,
                tagsBySource[change.Source].ToArray(),
                notesBySource[change.Source].ToArray());
        }

        return true;
    }

    public async Task<DomainResult> UpdateMetadata(FileInfo file, SourceMetadata metadata, CancellationToken ct)
    {
        var tags = await PrepareTags(file.FileId, [metadata], ct);
        var notes = PrepareNotes(file.FileId, metadata.Source, metadata.Notes).ToArray();

        return file.UpdateMetadata(metadata.Source, tags, notes);
    }

    public async Task<DomainResult> UpdateLocationTags(
        FileInfo file,
        IReadOnlyCollection<string> tags,
        CancellationToken ct)
    {
        var locations = tags.Select(x => new ActualizeTag("Location", x, null, null, TagOptions.None)).ToArray();
        var metadata = new SourceMetadata(WellKnownTagSources.Manual.Id, locations, []);
        var newLocationTags = await PrepareTags(file.FileId, [metadata], ct);

        var manualTagIds = file.Tags
            .Where(x => x.Source == WellKnownTagSources.Manual.Id)
            .Select(x => x.TagId)
            .ToArray();
        var presentedTags = await _tagRepository.GetBatch(manualTagIds, ct);
        var presentedLocationTagIds = presentedTags.Where(x => x.Type.Name == "Location").Select(x => x.Id).ToArray();

        return file.UpdateLocationTags(newLocationTags, presentedLocationTagIds);
    }

    private static IEnumerable<FileNote> PrepareNotes(
        Guid fileId,
        int source,
        IReadOnlyCollection<ActualizeNote> notes)
    {
        foreach (var fileNote in notes)
        {
            yield return FileNote.Create(
                fileId,
                fileNote.Label,
                fileNote.PositionFromLeft,
                fileNote.PositionFromTop,
                fileNote.Width,
                fileNote.Height,
                source,
                fileNote.SourceId);
        }
    }

    private async Task<IReadOnlyCollection<FileTag>> PrepareTags(
        Guid fileId,
        IReadOnlyCollection<SourceMetadata> sources,
        CancellationToken ct)
    {
        var typeNames = sources.SelectMany(x => x.Tags).Select(x => x.Type).Distinct().ToArray();
        if (typeNames.None())
            return [];

        var types = await _tagTypeRepository.GetOrCreateBatch(typeNames, ct);
        var typesByName = types.ToDictionary(x => x.Name);
        var requested = sources
            .SelectMany(source => source.Tags.Select(tag => new TagToProcess(source.Source, tag, typesByName[tag.Type])))
            .ToArray();

        var distinct = sources.Count == 1
            ? requested.DistinctBy(x => x.Id).ToArray()
            : requested.DistinctBy(x => (x.Source, x.Id)).GroupBy(x => x.Id).Select(CombineTagMetadata).ToArray();

        var existing = await _tagRepository.GetBatch(distinct.Select(x => x.Id).ToArray(), ct);
        var byId = existing.ToDictionary(x => new TagIdentifier(x.Name, x.Type.Id));
        var changes = distinct.Where(x => !byId.TryGetValue(x.Id, out var tag) || tag.NeedsUpdate(x.Metadata)).ToArray();

        if (changes.Any())
            await SaveTagChanges(changes, byId, ct);

        return requested.Select(x => new FileTag(fileId, byId[x.Id].Id, x.Tag.Value, x.Source)).ToArray();
    }

    private static TagToProcess CombineTagMetadata(IGrouping<TagIdentifier, TagToProcess> group)
    {
        var first = group.First();
        if (group.Count() == 1)
            return first;

        var hasValue = group.Any(x => x.Metadata.HasValue);
        var synonyms = group.SelectMany(x => x.Metadata.Synonyms ?? []).Distinct().ToArray();
        var options = group.Aggregate(TagOptions.None, (flags, x) => flags | x.Metadata.Options);

        return first with { Metadata = new TagMetadata(hasValue, synonyms, options) };
    }

    private async Task SaveTagChanges(
        IReadOnlyCollection<TagToProcess> changes,
        Dictionary<TagIdentifier, Tag> byId,
        CancellationToken ct)
    {
        var keys = changes.Select(x => x.Id).ToArray();
        await _tagRepository.LockForUpdate(keys, ct);
        var current = await _tagRepository.GetBatch(keys, ct);
        var locked = current.ToDictionary(x => new TagIdentifier(x.Name, x.Type.Id));
        var added = new List<Tag>();

        foreach (var change in changes)
        {
            var metadata = change.Metadata;
            if (!locked.TryGetValue(change.Id, out var tag))
            {
                tag = Tag.Create(change.Type, change.Tag.Name, metadata.HasValue, metadata.Synonyms, metadata.Options);
                added.Add(tag);
            }
            else if (tag.NeedsUpdate(metadata))
            {
                tag.UpdateMetadata(metadata);
                await _tagRepository.Update(tag);
            }

            byId[change.Id] = tag;
        }

        if (added.Any())
            await _tagRepository.CreateBatch(added);
    }

    private record TagToProcess(int Source, ActualizeTag Tag, TagType Type)
    {
        public TagIdentifier Id { get; } = new(Tag.Name, Type.Id);

        public TagMetadata Metadata { get; init; } = new(!string.IsNullOrWhiteSpace(Tag.Value), Tag.Synonyms, Tag.Options);
    }
}
