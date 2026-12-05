using System.Data;
using ImoutoRebirth.Common;
using ImoutoRebirth.Common.Cqrs.Abstract;
using ImoutoRebirth.Common.Cqrs.Behaviors;
using ImoutoRebirth.Common.Domain;
using ImoutoRebirth.Lilin.Application.Persistence;
using ImoutoRebirth.Lilin.Domain.FileInfoAggregate;
using ImoutoRebirth.Lilin.Domain.TagAggregate;
using ImoutoRebirth.Lilin.Domain.TagTypeAggregate;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;

namespace ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;

[CommandQuery(IsolationLevel.ReadCommitted)]
public record ActualizeFileInfoForSourceCommand(
    Guid FileId,
    int SourceId,
    IReadOnlyCollection<ActualizeTag> Tags,
    IReadOnlyCollection<ActualizeNote> Notes) : ICommand;

[CommandQuery(IsolationLevel.ReadCommitted)]
public record ActualizeLocationTagsCommand(
    Guid FileId,
    IReadOnlyCollection<string> LocationTags) : ICommand;

public record ActualizeTag(
    string Type,
    string Name,
    string? Value,
    IReadOnlyCollection<string>? Synonyms,
    TagOptions Options);

public record ActualizeNote(
    string? SourceId,
    string Label,
    int PositionFromLeft,
    int PositionFromTop,
    int Width,
    int Height);

internal class ActualizeFileInfoForSourceCommandHandler
    : ICommandHandler<ActualizeFileInfoForSourceCommand>
    , ICommandHandler<ActualizeLocationTagsCommand>
{
    private readonly ITagTypeRepository _tagTypeRepository;
    private readonly ITagRepository _tagRepository;
    private readonly IEventStorage _eventStorage;
    private readonly IFileInfoRepository _fileInfoRepository;

    public ActualizeFileInfoForSourceCommandHandler(
        ITagTypeRepository tagTypeRepository,
        ITagRepository tagRepository,
        IEventStorage eventStorage,
        IFileInfoRepository fileInfoRepository)
    {
        _tagTypeRepository = tagTypeRepository;
        _tagRepository = tagRepository;
        _eventStorage = eventStorage;
        _fileInfoRepository = fileInfoRepository;
    }

    public async Task Handle(ActualizeFileInfoForSourceCommand forSourceCommand, CancellationToken ct)
    {
        var (fileId, source, tags, notes) = forSourceCommand;
        WellKnownTagSources.ValidateId(source);

        var fileInfo = await _fileInfoRepository.Get(fileId, ct);

        var newFileTags = await PrepareTags(fileId, source, tags, ct);
        var newFileNotes = PrepareNotes(fileId, source, notes).ToList();
                
        var result = fileInfo.UpdateMetadata(source, newFileTags, newFileNotes);
        
        _eventStorage.AddRange(result);
        await _fileInfoRepository.Save(fileInfo);
    }

    public async Task Handle(ActualizeLocationTagsCommand command, CancellationToken ct)
    {
        var (fileId, tags) = command;

        var fileInfo = await _fileInfoRepository.Get(fileId, ct);
        var newLocationTags = await PrepareLocationTags(fileId, tags, ct);

        var manualTagIds = fileInfo.Tags
            .Where(x => x.Source == WellKnownTagSources.Manual.Id)
            .Select(x => x.TagId)
            .ToArray();
        var presentedTags = await _tagRepository.GetBatch(manualTagIds, ct);
        var presentedLocationTagIds = presentedTags.Where(x => x.Type.Name == "Location").Select(x => x.Id).ToList();

        var result = fileInfo.UpdateLocationTags(newLocationTags, presentedLocationTagIds);

        _eventStorage.AddRange(result);
        await _fileInfoRepository.Save(fileInfo);
    }

    private static IEnumerable<FileNote> PrepareNotes(
        Guid fileId, 
        int source,
        IReadOnlyCollection<ActualizeNote> notes)
    {
        if (notes.None())
            yield break;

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

    private Task<IReadOnlyCollection<FileTag>> PrepareLocationTags(
        Guid fileId,
        IReadOnlyCollection<string> tags,
        CancellationToken ct)
        => PrepareTags(
            fileId,
            WellKnownTagSources.Manual.Id,
            tags.Select(x => new ActualizeTag("Location", x, null, null, TagOptions.None)).ToArray(),
            ct);

    private async Task<IReadOnlyCollection<FileTag>> PrepareTags(
        Guid fileId,
        int source,
        IReadOnlyCollection<ActualizeTag> tags,
        CancellationToken ct)
    {
        if (tags.None())
            return [];

        var typeNames = tags.Select(x => x.Type).Distinct().ToArray();
        var types = await _tagTypeRepository.GetOrCreateBatch(typeNames, ct);
        var typesByName = types.ToDictionary(x => x.Name);
        var requested = tags.Select(x => new TagToProcess(x, typesByName[x.Type])).ToArray();
        var distinct = requested.DistinctBy(x => x.Id).ToArray();
        var existing = await _tagRepository.GetBatch(distinct.Select(x => x.Id).ToArray(), ct);
        var byId = existing.ToDictionary(x => new TagIdentifier(x.Name, x.Type.Id));
        var changes = distinct.Where(x => !byId.TryGetValue(x.Id, out var tag) || x.NeedsUpdate(tag)).ToArray();

        if (changes.Length > 0)
            await SaveTagChanges(changes, byId, ct);

        return requested.Select(x => new FileTag(fileId, byId[x.Id].Id, x.Tag.Value, source)).ToArray();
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
            var input = change.Tag;
            if (!locked.TryGetValue(change.Id, out var tag))
            {
                tag = Tag.Create(change.Type, input.Name, change.HasValue, input.Synonyms, input.Options);
                added.Add(tag);
            }
            else if (change.NeedsUpdate(tag))
            {
                tag.UpdateHasValue(change.HasValue);
                tag.UpdateSynonyms(input.Synonyms ?? []);
                tag.UpdateOptions(input.Options);
                await _tagRepository.Update(tag);
            }

            byId[change.Id] = tag;
        }

        if (added.Count > 0)
            await _tagRepository.CreateBatch(added);
    }

    private record TagToProcess(ActualizeTag Tag, TagType Type)
    {
        public TagIdentifier Id { get; } = new(Tag.Name, Type.Id);

        public bool HasValue => !string.IsNullOrWhiteSpace(Tag.Value);

        public bool NeedsUpdate(Tag existing)
            => existing.HasValue != HasValue
               || existing.Options != Tag.Options
               || Tag.Synonyms?.Any(x => !existing.Synonyms.Contains(x)) == true;
    }
}
