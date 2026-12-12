using ImoutoRebirth.Common;
using ImoutoRebirth.Common.Domain;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;

namespace ImoutoRebirth.Lilin.Domain.FileInfoAggregate;

public class FileInfo
{
    private List<FileTag> _tags;
    private List<FileNote> _notes;

    public Guid FileId { get; }

    public IReadOnlyCollection<FileTag> Tags => _tags;

    public IReadOnlyCollection<FileNote> Notes => _notes;

    public FileInfo(IEnumerable<FileTag> tags, IEnumerable<FileNote> notes, Guid fileId)
    {
        FileId = fileId;
        _tags = new List<FileTag>(tags);
        _notes = new List<FileNote>(notes);
    }

    public bool HasMetadata(int source)
        => _tags.Any(x => x.Source == source) || _notes.Any(x => x.Source == source);

    public DomainResult UpdateMetadata(
        int sourceId,
        IReadOnlyCollection<FileTag> newFileTags,
        IReadOnlyCollection<FileNote> newFileNotes)
    {
        ApplyMetadata(sourceId, newFileTags, newFileNotes);

        return [new FileInfoUpdatedDomainEvent(this, sourceId)];
    }

    public void ApplyMetadata(
        int sourceId,
        IReadOnlyCollection<FileTag> newFileTags,
        IReadOnlyCollection<FileNote> newFileNotes)
    {
        if (sourceId != WellKnownTagSources.Manual.Id)
        {
            _tags = _tags.Where(x => x.Source != sourceId).ToList();
            _notes = _notes.Where(x => x.Source != sourceId).ToList();
        }

        foreach (var tag in newFileTags)
        {
            if (_tags.Any(x => x.Equals(tag)))
                continue;

            _tags.Add(tag);
        }

        foreach (var note in newFileNotes)
        {
            _notes = _notes.Where(x => !x.IsSameIdentity(note)).ToList();
            _notes.Add(note);
        }
    }

    public DomainResult UpdateLocationTags(
        IReadOnlyCollection<FileTag> newLocationTags,
        IReadOnlyCollection<Guid> presentedLocationTagIds)
    {
        var locationTagIds = presentedLocationTagIds.ToHashSet();
        _tags.RemoveAll(x => x.Source == WellKnownTagSources.Manual.Id && locationTagIds.Contains(x.TagId));
        _tags.AddRange(newLocationTags.Distinct());

        return [new FileInfoUpdatedDomainEvent(this, WellKnownTagSources.Manual.Id)];
    }

    public DomainResult RemoveFileTag(Guid tagId, int source, string? value)
    {
        _tags.Remove(new FileTag(FileId, tagId, value, source));

        return [new FileInfoUpdatedDomainEvent(this, source)];
    }

    public DomainResult UpdateTags(IReadOnlyCollection<FileTag> fileTags, SameTagHandleStrategy sameTagHandleStrategy)
    {
        var sources = fileTags.Select(x => x.Source).Distinct().ToList();
        
        if (sources.Count > 1)
            throw new DomainException("Unable to update tags with different sources.");
        
        foreach (var newTag in fileTags)
        {
            UpdateTag(newTag, sameTagHandleStrategy);
        }
        
        return new DomainResult { new FileInfoUpdatedDomainEvent(this, sources.First()) };
    }

    private void UpdateTag(FileTag newTag, SameTagHandleStrategy sameTagHandleStrategy)
    {
        var containsSameTagWithSameValue = Tags.Any(x => x.Equals(newTag));
        if (containsSameTagWithSameValue)
            return;

        var sameTagWithDifferentValue = Tags.FirstOrDefault(x => x.IsSameIdentity(newTag));

        if (sameTagWithDifferentValue != null)
        {
            switch (sameTagHandleStrategy)
            {
                case SameTagHandleStrategy.ReplaceExistingValue:
                    sameTagWithDifferentValue.UpdateValue(newTag.Value);
                    break;
                case SameTagHandleStrategy.AddNewFileTag:
                    _tags.Add(newTag);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(sameTagHandleStrategy),
                        sameTagHandleStrategy,
                        null);
            }
        }
        else
        {
            _tags.Add(newTag);
        }
    }
}
