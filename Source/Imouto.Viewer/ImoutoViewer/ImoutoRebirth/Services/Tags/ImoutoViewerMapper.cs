using ImoutoRebirth.Room.WebApi.Client;
using ImoutoViewer.ImoutoRebirth.NavigatorArgs;
using Lilin = ImoutoRebirth.Lilin.WebApi.Client;

namespace ImoutoViewer.ImoutoRebirth.Services.Tags;

internal static class ImoutoViewerMapper
{
    public static IReadOnlyCollection<Model.TagType> MapToModel(this IReadOnlyCollection<Lilin.TagType> types)
        => types.Select(MapToModel).ToList();

    public static IReadOnlyCollection<Model.Tag> MapToModel(this IReadOnlyCollection<Lilin.Tag> tags)
        => tags.Select(MapToModel).ToList();

    public static IReadOnlyCollection<Model.FileTag> MapToModel(this IReadOnlyCollection<Lilin.DetailedFileTag> tags)
        => tags.Select(MapToModel).ToList();

    public static IReadOnlyCollection<Model.FileNote> MapToModel(this IReadOnlyCollection<Lilin.DetailedFileNote> notes)
        => notes.Select(MapToModel).ToList();

    public static IReadOnlyCollection<Model.File> MapToModel(this IReadOnlyCollection<CollectionFile> files)
        => files.Select(MapToModel).ToList();

    public static IReadOnlyCollection<Model.SearchTag> MapToModel(this IReadOnlyCollection<SearchTagDto> tags)
        => tags.Select(MapToModel).ToList();

    public static IReadOnlyCollection<Lilin.TagSearchEntry> MapToTagSearchEntries(
        this IReadOnlyCollection<Model.SearchTag> tags)
        => tags.Select(MapToTagSearchEntry).ToList();

    private static Model.TagType MapToModel(this Lilin.TagType type)
        => new(type.Id, type.Name, type.Color);

    private static Model.Tag MapToModel(this Lilin.Tag tag)
        => new(
            tag.Id,
            tag.Name,
            tag.Type.MapToModel(),
            tag.Synonyms.ToList(),
            tag.HasValue,
            tag.Count);

    private static Model.FileTag MapToModel(this Lilin.DetailedFileTag tag)
        => new(
            tag.FileId,
            tag.Tag.MapToModel(),
            tag.Value,
            MapSource(tag));

    private static Model.FileTagSourceInfo MapSource(Lilin.DetailedFileTag tag)
        => tag.TagSource is { } source
            ? new Model.FileTagSourceInfo(source.Id, source.Name, source.IsBuiltIn)
            : new Model.FileTagSourceInfo(
                (int)Enum.Parse<Model.FileTagSource>(tag.Source, ignoreCase: true),
                tag.Source,
                IsBuiltIn: true);

    private static Model.FileNote MapToModel(this Lilin.DetailedFileNote note)
        => new(
            FileId: note.FileId,
            Height: note.Height,
            Label: note.Label,
            PositionFromLeft: note.PositionFromLeft,
            PositionFromTop: note.PositionFromTop,
            Source: Enum.Parse<Model.FileTagSource>(note.Source, ignoreCase: true),
            SourceId: note.SourceId is null ? null : Convert.ToInt32(note.SourceId),
            Width: note.Width);

    private static Model.File MapToModel(this CollectionFile file)
        => new(file.Id, file.Path);

    private static Model.SearchTag MapToModel(this SearchTagDto tag)
        => new(tag.TagId, tag.Value, (Model.SearchType)tag.SearchType) { BuiltInSourcesOnly = tag.BuiltInSourcesOnly };

    private static Lilin.TagSearchEntry MapToTagSearchEntry(this Model.SearchTag tag)
        => new(tag.BuiltInSourcesOnly, tag.TagId, tag.SearchType.MapToTagSearchScope(), tag.Value);

    private static Lilin.TagSearchScope MapToTagSearchScope(this Model.SearchType type)
        => type switch
        {
            Model.SearchType.Include => Lilin.TagSearchScope.Included,
            Model.SearchType.Exclude => Lilin.TagSearchScope.Excluded,
            _ => throw new NotImplementedException(type.ToString())
        };
}
