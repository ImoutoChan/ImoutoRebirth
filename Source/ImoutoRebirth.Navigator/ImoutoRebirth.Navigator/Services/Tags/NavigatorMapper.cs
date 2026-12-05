using ImoutoRebirth.Room.WebApi.Client;
using LilinApi = ImoutoRebirth.Lilin.WebApi.Client;

namespace ImoutoRebirth.Navigator.Services.Tags;

internal static class NavigatorMapper
{
    public static IReadOnlyCollection<Model.TagType> MapToModel(this IReadOnlyCollection<LilinApi.TagType> types)
        => types.Select(MapToModel).ToList();

    public static IReadOnlyCollection<Model.Tag> MapToModel(this IReadOnlyCollection<LilinApi.Tag> tags)
        => tags.Select(MapToModel).ToList();

    public static IReadOnlyCollection<Model.FileTag> MapToModel(this IReadOnlyCollection<LilinApi.DetailedFileTag> tags)
        => tags.Select(MapToModel).ToList();

    public static IReadOnlyCollection<Model.FileNote> MapToModel(this IReadOnlyCollection<LilinApi.DetailedFileNote> notes)
        => notes.Select(MapToModel).ToList();

    public static IReadOnlyCollection<Model.File> MapToModel(this IReadOnlyCollection<CollectionFile> files)
        => files.Select(MapToModel).ToList();

    public static IReadOnlyCollection<LilinApi.FileTagRequest> MapToBindTags(this IReadOnlyCollection<Model.FileTag> tags)
        => tags.Select(MapToBindTag).ToList();

    public static IReadOnlyCollection<LilinApi.TagSearchEntry> MapToTagSearchEntries(
        this IReadOnlyCollection<Model.SearchTag> tags)
        => tags.Select(MapToTagSearchEntry).ToList();

    private static Model.TagType MapToModel(this LilinApi.TagType type)
        => new(type.Id, type.Name, type.Color);

    private static Model.Tag MapToModel(this LilinApi.Tag tag)
        => new(
            tag.Id,
            tag.Name,
            tag.Type.MapToModel(),
            tag.Synonyms.ToList(),
            tag.HasValue,
            tag.Options.HasFlag(LilinApi.TagOptions.Counter),
            tag.Count);

    private static Model.FileTag MapToModel(this LilinApi.DetailedFileTag tag)
        => new(
            tag.FileId,
            tag.Tag.MapToModel(),
            tag.Value,
            MapSource(tag));

    private static Model.FileTagSourceInfo MapSource(LilinApi.DetailedFileTag tag)
        => tag.TagSource is { } source
            ? new Model.FileTagSourceInfo(source.Id, source.Name, source.IsBuiltIn)
            : new Model.FileTagSourceInfo(
                (int)Enum.Parse<Model.FileTagSource>(tag.Source, ignoreCase: true),
                tag.Source,
                IsBuiltIn: true);

    private static Model.FileNote MapToModel(this LilinApi.DetailedFileNote note)
        => new(
            FileId: note.FileId,
            Height: note.Height,
            Width: note.Width,
            Label: note.Label,
            PositionFromLeft: note.PositionFromLeft,
            PositionFromTop: note.PositionFromTop,
            Source: Enum.Parse<Model.FileTagSource>(note.Source, ignoreCase: true),
            SourceId: note.SourceId is null ? null : Convert.ToInt32(note.SourceId));

    private static Model.File MapToModel(this CollectionFile file)
        => new(file.Id, file.Path);

    private static LilinApi.FileTagRequest MapToBindTag(this Model.FileTag tag)
        => new(tag.FileId, tag.Source.Id, tag.Tag.Id, tag.Value);

    private static LilinApi.TagSearchEntry MapToTagSearchEntry(this Model.SearchTag tag)
        => new(tag.BuiltInSourcesOnly, tag.Tag.Id, tag.SearchType.MapToTagSearchScope(), tag.Value);

    private static LilinApi.TagSearchScope MapToTagSearchScope(this Model.SearchType type)
        => type switch
        {
            Model.SearchType.Include => LilinApi.TagSearchScope.Included,
            Model.SearchType.Exclude => LilinApi.TagSearchScope.Excluded,
            _ => throw new NotImplementedException(type.ToString())
        };
}
