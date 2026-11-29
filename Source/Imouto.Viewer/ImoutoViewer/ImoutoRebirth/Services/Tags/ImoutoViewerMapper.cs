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

    public static IReadOnlyCollection<Model.FileNote> MapToModel(this IReadOnlyCollection<Lilin.FileNote> notes)
        => notes.Select(MapToModel).ToList();

    public static IReadOnlyCollection<Model.File> MapToModel(this IReadOnlyCollection<CollectionFile> files)
        => files.Select(MapToModel).ToList();

    public static IReadOnlyCollection<Model.SearchTag> MapToModel(this IReadOnlyCollection<SearchTagDto> tags)
        => tags.Select(MapToModel).ToList();

    public static IReadOnlyCollection<Lilin.TagSearchEntry> MapToTagSearchEntries(
        this IReadOnlyCollection<Model.SearchTag> tags)
        => tags.Select(MapToTagSearchEntry).ToList();

    public static Lilin.MetadataSource MapToMetadataSource(this Model.FileTagSource source)
        => source switch
        {
            Model.FileTagSource.Yandere => Lilin.MetadataSource.Yandere,
            Model.FileTagSource.Danbooru => Lilin.MetadataSource.Danbooru,
            Model.FileTagSource.Sankaku => Lilin.MetadataSource.Sankaku,
            Model.FileTagSource.Manual => Lilin.MetadataSource.Manual,
            Model.FileTagSource.Gelbooru => Lilin.MetadataSource.Gelbooru,
            Model.FileTagSource.Rule34 => Lilin.MetadataSource.Rule34,
            Model.FileTagSource.ExHentai => Lilin.MetadataSource.ExHentai,
            Model.FileTagSource.Schale => Lilin.MetadataSource.Schale,
            Model.FileTagSource.Lamia => Lilin.MetadataSource.Lamia,
            _ => throw new NotImplementedException(source.ToString())
        };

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
            tag.Source.MapToModel());

    private static Model.FileNote MapToModel(this Lilin.FileNote note)
        => new(
            FileId: note.FileId,
            Height: note.Height,
            Label: note.Label,
            PositionFromLeft: note.PositionFromLeft,
            PositionFromTop: note.PositionFromTop,
            Source: note.Source.MapToModel(),
            SourceId: note.SourceId is null ? null : Convert.ToInt32(note.SourceId),
            Width: note.Width);

    private static Model.File MapToModel(this CollectionFile file)
        => new(file.Id, file.Path);

    private static Model.SearchTag MapToModel(this SearchTagDto tag)
        => new(tag.TagId, tag.Value, (Model.SearchType)tag.SearchType);

    private static Lilin.TagSearchEntry MapToTagSearchEntry(this Model.SearchTag tag)
        => new(tag.TagId, tag.SearchType.MapToTagSearchScope(), tag.Value);

    private static Lilin.TagSearchScope MapToTagSearchScope(this Model.SearchType type)
        => type switch
        {
            Model.SearchType.Include => Lilin.TagSearchScope.Included,
            Model.SearchType.Exclude => Lilin.TagSearchScope.Excluded,
            _ => throw new NotImplementedException(type.ToString())
        };

    private static Model.FileTagSource MapToModel(this Lilin.MetadataSource source)
        => source switch
        {
            Lilin.MetadataSource.Yandere => Model.FileTagSource.Yandere,
            Lilin.MetadataSource.Danbooru => Model.FileTagSource.Danbooru,
            Lilin.MetadataSource.Sankaku => Model.FileTagSource.Sankaku,
            Lilin.MetadataSource.Manual => Model.FileTagSource.Manual,
            Lilin.MetadataSource.Gelbooru => Model.FileTagSource.Gelbooru,
            Lilin.MetadataSource.Rule34 => Model.FileTagSource.Rule34,
            Lilin.MetadataSource.ExHentai => Model.FileTagSource.ExHentai,
            Lilin.MetadataSource.Schale => Model.FileTagSource.Schale,
            Lilin.MetadataSource.Lamia => Model.FileTagSource.Lamia,
            _ => throw new NotImplementedException(source.ToString())
        };
}
