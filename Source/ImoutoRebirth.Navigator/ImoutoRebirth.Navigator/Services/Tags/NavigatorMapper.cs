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

    public static IReadOnlyCollection<Model.FileNote> MapToModel(this IReadOnlyCollection<LilinApi.FileNote> notes)
        => notes.Select(MapToModel).ToList();

    public static IReadOnlyCollection<Model.File> MapToModel(this IReadOnlyCollection<CollectionFile> files)
        => files.Select(MapToModel).ToList();

    public static IReadOnlyCollection<LilinApi.BindTag> MapToBindTags(this IReadOnlyCollection<Model.FileTag> tags)
        => tags.Select(MapToBindTag).ToList();

    public static IReadOnlyCollection<LilinApi.TagSearchEntry> MapToTagSearchEntries(
        this IReadOnlyCollection<Model.SearchTag> tags)
        => tags.Select(MapToTagSearchEntry).ToList();

    public static LilinApi.MetadataSource MapToMetadataSource(this Model.FileTagSource source)
        => source switch
        {
            Model.FileTagSource.Yandere => LilinApi.MetadataSource.Yandere,
            Model.FileTagSource.Danbooru => LilinApi.MetadataSource.Danbooru,
            Model.FileTagSource.Sankaku => LilinApi.MetadataSource.Sankaku,
            Model.FileTagSource.Manual => LilinApi.MetadataSource.Manual,
            Model.FileTagSource.Gelbooru => LilinApi.MetadataSource.Gelbooru,
            Model.FileTagSource.Rule34 => LilinApi.MetadataSource.Rule34,
            Model.FileTagSource.ExHentai => LilinApi.MetadataSource.ExHentai,
            Model.FileTagSource.Schale => LilinApi.MetadataSource.Schale,
            Model.FileTagSource.Lamia => LilinApi.MetadataSource.Lamia,
            _ => throw new NotImplementedException(source.ToString())
        };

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
            tag.Source.MapToModel());

    private static Model.FileNote MapToModel(this LilinApi.FileNote note)
        => new(
            FileId: note.FileId,
            Height: note.Height,
            Width: note.Width,
            Label: note.Label,
            PositionFromLeft: note.PositionFromLeft,
            PositionFromTop: note.PositionFromTop,
            Source: note.Source.MapToModel(),
            SourceId: note.SourceId is null ? null : Convert.ToInt32(note.SourceId));

    private static Model.File MapToModel(this CollectionFile file)
        => new(file.Id, file.Path);

    private static LilinApi.BindTag MapToBindTag(this Model.FileTag tag)
        => new(tag.FileId, tag.Source.MapToMetadataSource(), tag.Tag.Id, tag.Value);

    private static LilinApi.TagSearchEntry MapToTagSearchEntry(this Model.SearchTag tag)
        => new(tag.Tag.Id, tag.SearchType.MapToTagSearchScope(), tag.Value);

    private static LilinApi.TagSearchScope MapToTagSearchScope(this Model.SearchType type)
        => type switch
        {
            Model.SearchType.Include => LilinApi.TagSearchScope.Included,
            Model.SearchType.Exclude => LilinApi.TagSearchScope.Excluded,
            _ => throw new NotImplementedException(type.ToString())
        };

    private static Model.FileTagSource MapToModel(this LilinApi.MetadataSource source)
        => source switch
        {
            LilinApi.MetadataSource.Yandere => Model.FileTagSource.Yandere,
            LilinApi.MetadataSource.Danbooru => Model.FileTagSource.Danbooru,
            LilinApi.MetadataSource.Sankaku => Model.FileTagSource.Sankaku,
            LilinApi.MetadataSource.Manual => Model.FileTagSource.Manual,
            LilinApi.MetadataSource.Gelbooru => Model.FileTagSource.Gelbooru,
            LilinApi.MetadataSource.Rule34 => Model.FileTagSource.Rule34,
            LilinApi.MetadataSource.ExHentai => Model.FileTagSource.ExHentai,
            LilinApi.MetadataSource.Schale => Model.FileTagSource.Schale,
            LilinApi.MetadataSource.Lamia => Model.FileTagSource.Lamia,
            _ => throw new NotImplementedException(source.ToString())
        };
}
