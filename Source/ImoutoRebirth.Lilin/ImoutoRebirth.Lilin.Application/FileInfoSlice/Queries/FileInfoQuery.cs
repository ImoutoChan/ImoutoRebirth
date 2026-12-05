using ImoutoRebirth.Common.Cqrs.Abstract;
using ImoutoRebirth.Lilin.Domain.TagAggregate;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;

namespace ImoutoRebirth.Lilin.Application.FileInfoSlice.Queries;

public record FileInfoQuery(Guid FileId, bool IncludeCustomSources = false) : IQuery<DetailedFileInfo>;

public record DetailedFileInfo(Guid FileId, IReadOnlyCollection<DetailedFileTag> Tags, IReadOnlyCollection<DetailedFileNote> Notes);

public record DetailedFileTag(
    Guid FileId,
    Tag Tag,
    string? Value,
    TagSource TagSource)
{
    public string Source => TagSource.Name;
}

public record DetailedFileNote(
    Guid FileId,
    string Label,
    int PositionFromLeft,
    int PositionFromTop,
    int Width,
    int Height,
    string Source,
    string? SourceId);
